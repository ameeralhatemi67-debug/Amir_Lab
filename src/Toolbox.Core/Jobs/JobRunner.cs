using Toolbox.Core.Actions;
using Toolbox.Core.Inputs;
using Toolbox.Core.Output;

namespace Toolbox.Core.Jobs;

/// <summary>
/// Runs jobs off the UI thread with bounded concurrency shared across all jobs, so large batches
/// cannot overwhelm the computer. Each item is verified before its outputs are committed.
/// </summary>
public sealed class JobRunner
{
    private const int DiskFullHResult = unchecked((int)0x80070070);
    private const int HandleDiskFullHResult = unchecked((int)0x80070027);

    private readonly IReadOnlyDictionary<string, IActionHandler> _handlers;
    private readonly OutputManager _outputs;
    private readonly IOutputVerifier _verifier;
    private readonly SemaphoreSlim _slots;
    private readonly HashSet<Job> _active = [];

    public JobRunner(IEnumerable<IActionHandler> handlers, OutputManager outputs, IOutputVerifier verifier, int? maxConcurrency = null)
    {
        _handlers = handlers.ToDictionary(h => h.ActionId, StringComparer.OrdinalIgnoreCase);
        _outputs = outputs;
        _verifier = verifier;
        MaxConcurrency = maxConcurrency ?? Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        _slots = new SemaphoreSlim(MaxConcurrency, MaxConcurrency);
    }

    public int MaxConcurrency { get; }

    /// <summary>Raised once per job when every item has finished (history, notifications).</summary>
    public event Action<Job>? JobFinished;

    public bool CanRun(string actionId) => _handlers.ContainsKey(actionId);

    /// <summary>Jobs that have not finished yet.</summary>
    public IReadOnlyList<Job> Active
    {
        get { lock (_active) return _active.ToList(); }
    }

    /// <summary>
    /// Cancels every running job and waits (up to <paramref name="wait"/>) for them to stop, so their
    /// temporary files are discarded. Finished outputs are kept. Returns false if some did not stop in time.
    /// </summary>
    public bool CancelAll(TimeSpan wait)
    {
        var jobs = Active;
        foreach (var job in jobs) job.Cancel();
        return jobs.Count == 0 || Task.WaitAll(jobs.Select(j => j.Completion).ToArray(), wait);
    }

    public Job Start(JobRequest request)
    {
        var action = CapabilityMap.Get(request.ActionId);
        if (!_handlers.TryGetValue(action.Id, out var handler))
            throw new ProcessingException($"\"{action.Title}\" is not implemented yet.");

        var options = (request.Options ?? new ActionOptions()).WithDefaults(action);
        var probed = FileProbe.ProbeAll(request.InputPaths);
        var items = BuildItems(action, options, probed);
        var job = new Job(request, action, options, items);
        lock (_active) _active.Add(job);

        _ = RunAsync(job, handler);
        return job;
    }

    /// <summary>Starts a new job containing only the failed items of a finished job.</summary>
    public Job? RetryFailed(Job job)
    {
        var failed = job.Items.Where(i => i.State == JobItemState.Failed).SelectMany(i => i.Inputs).Select(f => f.Path).ToList();
        if (failed.Count == 0) return null;
        return Start(job.Request with { InputPaths = failed });
    }

    private static List<JobItem> BuildItems(ActionDefinition action, ActionOptions options, IReadOnlyList<ProbedFile> probed)
    {
        var items = new List<JobItem>();
        var accepted = new List<ProbedFile>();

        foreach (var file in probed)
        {
            var verdict = CapabilityMap.Evaluate(action, [file]);
            if (verdict.IsEnabled) accepted.Add(file);
            else if (file.Problem == FileProbe.InUseProblem)
                items.Add(new JobItem([file], JobItemState.Failed, FileProbe.InUseProblem) { InUse = true });
            else items.Add(new JobItem([file], JobItemState.Skipped, verdict.Reason));
        }

        if (action.Arity == InputArity.Combined)
        {
            if (accepted.Count > 0)
            {
                var ordered = options.GetString("order", "name") == "given"
                    ? accepted
                    : accepted.OrderBy(f => f.Name, NaturalComparer.Instance).ToList();
                items.Insert(0, new JobItem(ordered));
            }
        }
        else
        {
            items.InsertRange(0, accepted.Select(f => new JobItem([f])));
        }
        return items;
    }

    private async Task RunAsync(Job job, IActionHandler handler)
    {
        await Task.Yield();
        var runnable = job.Items.Where(i => i.State == JobItemState.Queued).ToList();
        try
        {
            await Task.WhenAll(runnable.Select(item => RunItemAsync(job, handler, item)));
        }
        finally
        {
            lock (_active) _active.Remove(job);
            job.MarkFinished();
            JobFinished?.Invoke(job);
        }
    }

    private async Task RunItemAsync(Job job, IActionHandler handler, JobItem item)
    {
        var ct = job.Cancellation;
        try
        {
            await _slots.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            item.State = JobItemState.Cancelled;
            job.NotifyChanged();
            return;
        }

        var context = new ItemContext(item, job.Action, job.Options, _outputs, ct, job.NotifyChanged);
        try
        {
            item.State = JobItemState.Running;
            job.NotifyChanged();

            await Task.Run(() => handler.RunAsync(context), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            var committed = new List<OutputRecord>();
            var slots = context.Slots.ToList();
            if (slots.Count == 0 && job.Action.Output is not null)
                throw new ProcessingException("The action finished without producing a file.");

            // Verify everything first so a partly broken result never appears as a success.
            var verifications = slots.Select(s => (Slot: s, Result: _verifier.Verify(s.TempPath, s.Expected))).ToList();
            var bad = verifications.FirstOrDefault(v => !v.Result.Ok);
            if (bad.Slot is not null)
                throw new ProcessingException($"The produced file did not pass verification: {bad.Result.Problem}");

            foreach (var (slot, result) in verifications)
                committed.Add(_outputs.Commit(slot, result));

            item.SetOutputs(committed);
            if (slots.FirstOrDefault(s => s.UsedFallback) is { } fallback)
            {
                var reason = fallback.FallbackReason ?? "the destination folder could not be written to";
                item.AddNote($"Saved in \"{Path.GetDirectoryName(committed.First(o => o.UsedFallbackFolder).Path)}\" instead because {reason}.");
            }
            item.Progress = 1;
            item.State = JobItemState.Completed;
        }
        catch (OperationCanceledException)
        {
            item.State = JobItemState.Cancelled;
        }
        catch (Exception ex)
        {
            item.InUse = IsInUse(ex);
            item.Error = item.InUse ? InUseMessage : Describe(ex);
            item.State = JobItemState.Failed;
            Diagnostics.Log.Error($"Job {job.Id} item '{item.Label}' failed", ex);
        }
        finally
        {
            foreach (var slot in context.Slots) _outputs.Discard(slot);
            _slots.Release();
            job.NotifyChanged();
        }
    }

    /// <summary>Windows' "being used by another process" (sharing violation) and "locked a portion" (lock violation).</summary>
    public const int SharingViolationHResult = unchecked((int)0x80070020);
    public const int LockViolationHResult = unchecked((int)0x80070021);

    public const string InUseMessage = "The file is open in another program, so it can't be read.";

    /// <summary>True when the failure, or anything it wraps, is a file held open by another program.</summary>
    public static bool IsInUse(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is IOException { HResult: SharingViolationHResult or LockViolationHResult }) return true;
        return false;
    }

    internal static string Describe(Exception ex) => ex switch
    {
        ProcessingException p => p.Message,
        UnauthorizedAccessException => "Access was denied. Check that the file is not open elsewhere and that you can write to the destination.",
        IOException io when io.HResult is DiskFullHResult or HandleDiskFullHResult => "The destination drive ran out of free space while saving. Nothing was kept; free up space and try again.",
        FileNotFoundException => "The file could not be found. It may have been moved or deleted.",
        IOException io => $"A file error occurred: {io.Message}",
        OutOfMemoryException => "The file is too large to process with the available memory.",
        _ => $"Unexpected error: {ex.Message}",
    };
}
