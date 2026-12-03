using Toolbox.Core.Diagnostics;
using Toolbox.Core.Inputs;
using Toolbox.Core.Output;
using Toolbox.Processing.Files;
using Toolbox.Windows.Longshot;
using Toolbox.Windows.Longshot.Video;

namespace Toolbox.Windows.Editors;

/// <summary>
/// One finished copy. <see cref="Note"/> says in plain English what was done or why nothing could be
/// ("Saved as PNG · Colours reduced", "Signed PDFs are kept unchanged"); <see cref="Format"/> is the
/// extension of the copy (with the dot) when it differs from the original's.
/// </summary>
internal sealed record SizeCopyResult(string Path, long Original, long Size, string? Note = null, string? Format = null);

internal static class FileSizeCopy
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".mpg", ".mpeg",
    };

    internal static async Task<SizeCopyResult> Make(string source, long target, bool allowZip, OutputPolicy policy,
        IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        cancel.ThrowIfCancellationRequested();
        var input = FileProbe.Probe(source);
        var originalSize = new FileInfo(source).Length;
        string extension = IOPath.GetExtension(source), chosenExtension = extension;
        string folder = policy.Location == OutputLocation.Folder && !string.IsNullOrWhiteSpace(policy.Folder) ? policy.Folder : IOPath.GetDirectoryName(source)!;
        string candidate = Reserve(folder);
        string? archive = null;
        try
        {
            long chosenSize = originalSize;
            string? chosen = null;
            var notes = new List<string>();
            if (originalSize <= target) notes.Add("Already under the limit, so it was copied as it is");
            else
            {
                try
                {
                    var reduction = await Reduce(source, input, extension, target, candidate, progress, cancel);
                    if (!reduction.Produced) notes.Add(reduction.Reason ?? "This file can't be made smaller in its own format");
                    else if (new FileInfo(candidate).Length is > 0 and var candidateSize && candidateSize < chosenSize)
                    {
                        chosen = candidate;
                        chosenSize = candidateSize;
                        chosenExtension = reduction.OutputExtension ?? extension;
                        if (reduction.Note is not null) notes.Add(reduction.Note);
                    }
                    else notes.Add("It was already about as small as this type can be, so the original size was kept");
                }
                catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
                {
                    Log.Warn($"File resize could not re-encode {IOPath.GetFileName(source)}: {ex}");
                    notes.Add(Describe(ex));
                }

                cancel.ThrowIfCancellationRequested();
                if (allowZip && chosenSize > target && !extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    archive = IOPath.Combine(IOPath.GetDirectoryName(candidate)!, $".amirlap-{Guid.NewGuid():N}.tmp");
                    await Task.Run(() => FileReduction.Archive(source, archive), cancel);
                    long archived = new FileInfo(archive).Length;
                    if (archived < chosenSize)
                    {
                        chosen = archive;
                        chosenSize = archived;
                        chosenExtension = ".zip";
                        notes.Clear();
                        notes.Add("Saved as ZIP: the contents are kept exactly");
                    }
                }
            }
            if (chosen is null)
            {
                await Task.Run(() => File.Copy(source, candidate, overwrite: true), cancel);
                chosen = candidate;
                chosenSize = new FileInfo(candidate).Length;
                if (originalSize > target && notes.Count == 0) notes.Add("The original size was kept");
            }
            cancel.ThrowIfCancellationRequested();
            string output = Commit(chosen, source, chosenExtension, policy.NamingPattern);
            string? format = chosenExtension.Equals(extension, StringComparison.OrdinalIgnoreCase) ? null : chosenExtension;
            return new SizeCopyResult(output, originalSize, chosenSize, notes.Count == 0 ? null : string.Join(" · ", notes), format);
        }
        finally
        {
            File.Delete(candidate);
            if (archive is not null) File.Delete(archive);
        }

        string Reserve(string directory)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var temporary = IOPath.Combine(directory, $".amirlap-{Guid.NewGuid():N}.tmp");
                using (File.Create(temporary)) { }
                // Windows' encoder needs a free name. The GUID keeps this path unique to the job.
                File.Delete(temporary);
                return temporary;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && !string.Equals(directory, policy.FallbackFolder, StringComparison.OrdinalIgnoreCase))
            {
                return Reserve(policy.FallbackFolder);
            }
        }
    }

    /// <summary>Makes the smaller copy at <paramref name="candidate"/> the way that suits the type; says why when it can't.</summary>
    private static async Task<ReductionResult> Reduce(string source, ProbedFile input, string extension, long target, string candidate,
        IProgress<double>? progress, CancellationToken cancel)
    {
        if (VideoExtensions.Contains(extension))
        {
            VideoFileInfo info;
            try { info = await VideoFiles.DescribeAsync(source); }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                Log.Warn($"Video could not be read: {ex.Message}");
                return ReductionResult.None("Windows can't decode this video here");
            }
            double fps = info.FrameRateNumerator == 0 ? 30 : (double)info.FrameRateNumerator / Math.Max(1, info.FrameRateDenominator);
            double duration = Math.Max(0.1, info.Duration.TotalSeconds);
            var bitrate = (uint)Math.Clamp(target * 7.4 / duration - (info.HasAudio ? 200_000 : 0), 64_000, 40_000_000);
            double scale = Math.Min(1, Math.Sqrt((double)bitrate / CaptureQuality.VideoBitrate(info.Width, info.Height, fps, 100)));
            var (width, height) = CaptureQuality.Size(info.Width, info.Height, Math.Clamp((int)Math.Round(scale * 100), 25, 100), 0, video: true);
            await VideoFiles.ResizeAsync(source, info, width, height, 100, candidate, progress, targetBitrate: bitrate, cancel: cancel);
            cancel.ThrowIfCancellationRequested();
            var notes = new List<string>();
            if (!extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase)) notes.Add("Saved as MP4");
            notes.Add(info.HasAudio ? "sound kept" : "no sound in the original");
            if (width != info.Width) notes.Add($"{info.Width} × {info.Height} → {width} × {height} px");
            return ReductionResult.Saved(string.Join(" · ", notes), ".mp4");
        }
        if (AudioFiles.Extensions.Contains(extension))
        {
            var audio = await AudioFiles.ReduceAsync(source, target, candidate, progress, cancel);
            return ReductionResult.Saved(audio.Note, audio.Extension);
        }
        return await Task.Run(() => FileReduction.TryReduce(input, target, candidate, cancel), cancel);
    }

    /// <summary>A short plain-English reason for a failure; never a stack trace.</summary>
    private static string Describe(Exception ex) => ex switch
    {
        AudioException audio => audio.Message,
        InvalidOperationException when ex.Message.Contains("CodecNotFound") => "Windows can't decode this video here",
        InvalidOperationException when ex.Message.Contains("InvalidProfile") => "Windows couldn't encode a video at this size",
        InvalidOperationException when ex.Message.Contains("Windows couldn't encode") => "Windows couldn't make a smaller copy of this video",
        System.Runtime.InteropServices.COMException => "Windows couldn't read or encode this media file here",
        IOException or UnauthorizedAccessException => $"The file couldn't be read or written ({ex.Message.TrimEnd('.')})",
        _ => $"It couldn't be made smaller ({ex.Message.TrimEnd('.')})",
    };

    private static string Commit(string temp, string source, string extension, string namingPattern)
    {
        string name = OutputNamer.Compose(namingPattern, new NameParts(IOPath.GetFileNameWithoutExtension(source), " Resized", extension));
        string directory = IOPath.GetDirectoryName(temp)!;
        string output = IOPath.Combine(directory, name);
        for (int i = 2; ; i++)
        {
            try { File.Move(temp, output, overwrite: false); return output; }
            catch (IOException) when (File.Exists(output))
            {
                output = IOPath.Combine(directory, OutputNamer.WithCollisionIndex(name, i));
            }
        }
    }
}
