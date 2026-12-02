using Toolbox.Core.Diagnostics;
using Toolbox.Core.Inputs;
using Toolbox.Core.Output;
using Toolbox.Processing.Files;
using Toolbox.Windows.Longshot;
using Toolbox.Windows.Longshot.Video;

namespace Toolbox.Windows.Editors;

internal sealed record SizeCopyResult(string Path, long Original, long Size, string? Note = null);

internal static class FileSizeCopy
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".mpg", ".mpeg",
    };

    internal static async Task<SizeCopyResult> Make(string source, long target, bool allowZip, OutputPolicy policy)
    {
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
            string? note = null;
            if (originalSize > target)
            {
                try
                {
                    bool reduced;
                    if (VideoExtensions.Contains(extension))
                    {
                        var info = await VideoFiles.DescribeAsync(source);
                        double fps = info.FrameRateNumerator == 0 ? 30 : (double)info.FrameRateNumerator / Math.Max(1, info.FrameRateDenominator);
                        double duration = Math.Max(0.1, info.Duration.TotalSeconds);
                        var bitrate = (uint)Math.Clamp(target * 7.4 / duration - (info.HasAudio ? 200_000 : 0), 64_000, 40_000_000);
                        double scale = Math.Min(1, Math.Sqrt((double)bitrate / CaptureQuality.VideoBitrate(info.Width, info.Height, fps, 100)));
                        var (width, height) = CaptureQuality.Size(info.Width, info.Height, Math.Clamp((int)Math.Round(scale * 100), 25, 100), 0, video: true);
                        await VideoFiles.ResizeAsync(source, info, width, height, 100, candidate, targetBitrate: bitrate);
                        reduced = true;
                    }
                    else
                    {
                        var reduction = await Task.Run(() => FileReduction.TryReduce(input, target, candidate));
                        reduced = reduction.Produced;
                        note = reduction.Reason;
                    }

                    if (reduced && new FileInfo(candidate).Length is > 0 and var candidateSize && candidateSize < chosenSize)
                    {
                        chosen = candidate;
                        chosenSize = candidateSize;
                        if (VideoExtensions.Contains(extension)) chosenExtension = ".mp4";
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Log.Warn($"File resize could not re-encode {IOPath.GetFileName(source)}: {ex.Message}");
                }

                if (allowZip && chosenSize > target && !extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    archive = IOPath.Combine(IOPath.GetDirectoryName(candidate)!, $".amirlap-{Guid.NewGuid():N}.tmp");
                    await Task.Run(() => FileReduction.Archive(source, archive));
                    long archived = new FileInfo(archive).Length;
                    if (archived < chosenSize)
                    {
                        chosen = archive;
                        chosenSize = archived;
                        chosenExtension = ".zip";
                    }
                }
            }
            if (chosen is null)
            {
                await Task.Run(() => File.Copy(source, candidate, overwrite: true));
                chosen = candidate;
                chosenSize = new FileInfo(candidate).Length;
            }
            string output = Commit(chosen, source, chosenExtension, policy.NamingPattern);
            return new SizeCopyResult(output, originalSize, chosenSize, note);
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
