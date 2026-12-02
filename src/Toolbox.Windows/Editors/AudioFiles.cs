using System.IO;
using System.Globalization;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace Toolbox.Windows.Editors;

/// <summary>What making an audio file smaller produced: the new format and a plain-English note.</summary>
internal sealed record AudioReduction(string Extension, string Note, uint Bitrate);

/// <summary>Thrown with a message that is fit to show the person ("Windows can't decode this audio here").</summary>
internal sealed class AudioException(string message) : Exception(message);

/// <summary>
/// Audio files made smaller with Windows' own media pipeline (the same one the video copy uses): the
/// bitrate is worked out from the size limit and the length, then the audio is encoded again as M4A
/// (AAC) or MP3. Nothing here reads anything but the file it is given.
/// </summary>
internal static class AudioFiles
{
    public static readonly IReadOnlySet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".m4a", ".aac", ".wav", ".wma", ".flac", ".ogg", ".oga", ".opus",
    };

    public const uint MinBitrate = 32_000, MaxBitrate = 320_000;

    /// <summary>Bitrates tried from the ideal one downwards (bits a second).</summary>
    private static readonly uint[] Rates = [320_000, 256_000, 192_000, 160_000, 128_000, 112_000, 96_000, 80_000, 64_000, 48_000, 40_000, 32_000];

    /// <summary>The bitrate that makes a file of <paramref name="seconds"/> fit <paramref name="target"/> bytes, with a little room for the container.</summary>
    public static uint BitrateFor(long target, double seconds) =>
        (uint)Math.Clamp(target * 8.0 / Math.Max(0.1, seconds) * 0.94, MinBitrate, MaxBitrate);

    public static async Task<AudioReduction> ReduceAsync(string source, long target, string output, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        double seconds = await LengthAsync(source);
        uint ideal = BitrateFor(target, seconds);
        bool mp3First = IOPath.GetExtension(source).Equals(".mp3", StringComparison.OrdinalIgnoreCase);
        string[] formats = mp3First ? [".mp3", ".m4a"] : [".m4a", ".mp3"];
        bool anyWorked = false;

        foreach (string format in formats)
        {
            var rates = Rates.Where(r => r <= ideal).DefaultIfEmpty(MinBitrate).ToArray();
            for (int i = 0; i < rates.Length; i++)
            {
                cancel.ThrowIfCancellationRequested();
                uint rate = rates[i];
                string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    if (!await TryRateAsync(source, temp, format, rate, progress, cancel)) continue;
                    anyWorked = true;
                    long size = new FileInfo(temp).Length;
                    bool last = i == rates.Length - 1;
                    if (size > target && !last) continue; // the encoder overshot: try the next bitrate down
                    File.Move(temp, output, overwrite: true);
                    string name = format.TrimStart('.').ToUpperInvariant();
                    string kbps = (rate / 1000).ToString(CultureInfo.InvariantCulture);
                    return new AudioReduction(format, size <= target ? $"Saved as {name} at {kbps} kbps" : $"Saved as {name} at {kbps} kbps, the lowest quality allowed", rate);
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }
        }
        throw new AudioException(anyWorked
            ? "Windows couldn't make a smaller copy of this audio here."
            : "Windows can't decode this audio here.");
    }

    /// <summary>Encodes at a bitrate, trying the channel and sample-rate choices the encoder accepts for it. False when none worked.</summary>
    private static async Task<bool> TryRateAsync(string source, string temp, string format, uint rate, IProgress<double>? progress, CancellationToken cancel)
    {
        foreach (var (channels, sampleRate) in Variants(rate))
        {
            var profile = format == ".mp3" ? MediaEncodingProfile.CreateMp3(AudioEncodingQuality.Medium) : MediaEncodingProfile.CreateM4a(AudioEncodingQuality.Medium);
            profile.Audio.Bitrate = rate;
            profile.Audio.ChannelCount = channels;
            profile.Audio.SampleRate = sampleRate;
            if (File.Exists(temp)) File.Delete(temp);
            try
            {
                if (await TranscodeAsync(source, temp, profile, progress, cancel) is null) return true;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ArgumentException) { }
        }
        return false;
    }

    /// <summary>Channel and sample-rate choices for a bitrate: the encoders accept low bitrates only with fewer channels or a lower rate.</summary>
    private static IEnumerable<(uint Channels, uint SampleRate)> Variants(uint rate)
    {
        yield return (2, 44100);
        if (rate >= 96_000) yield return (2, 48000);
        yield return (1, 44100);
        yield return (1, 32000);
        yield return (1, 24000);
        yield return (1, 22050);
    }

    /// <summary>The length in seconds, from Windows' music properties (or the header of a WAV file).</summary>
    private static async Task<double> LengthAsync(string source)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(source);
            var music = await file.Properties.GetMusicPropertiesAsync();
            if (music.Duration > TimeSpan.Zero) return music.Duration.TotalSeconds;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { }
        if (WavSeconds(source) is { } wav) return wav;
        throw new AudioException("Windows can't read how long this audio is here, so it can't be sized.");
    }

    private static double? WavSeconds(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            if (new string(reader.ReadChars(4)) != "RIFF") return null;
            reader.ReadInt32();
            if (new string(reader.ReadChars(4)) != "WAVE") return null;
            int byteRate = 0;
            while (stream.Position + 8 <= stream.Length)
            {
                string id = new(reader.ReadChars(4));
                int size = reader.ReadInt32();
                if (id == "fmt ") { reader.ReadInt32(); byteRate = reader.ReadInt32(); stream.Position += size - 8; }
                else if (id == "data") return byteRate > 0 ? (double)(size > 0 ? size : stream.Length - stream.Position) / byteRate : null;
                else stream.Position += size + (size & 1);
            }
        }
        catch (Exception ex) when (ex is IOException or EndOfStreamException or ArgumentException) { }
        return null;
    }

    /// <summary>Returns null when the copy was written, otherwise Windows' reason it could not be.</summary>
    private static async Task<string?> TranscodeAsync(string path, string output, MediaEncodingProfile profile, IProgress<double>? progress, CancellationToken cancel)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var outputStream = new FileStream(output, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        var transcoder = new MediaTranscoder { HardwareAccelerationEnabled = false, AlwaysReencode = true };
        var prepared = await transcoder.PrepareStreamTranscodeAsync(
            WindowsRuntimeStreamExtensions.AsRandomAccessStream(input), WindowsRuntimeStreamExtensions.AsRandomAccessStream(outputStream), profile);
        if (!prepared.CanTranscode) return prepared.FailureReason.ToString();
        var run = prepared.TranscodeAsync();
        run.Progress = (_, p) => progress?.Report(p / 100.0);
        using (cancel.Register(() => run.Cancel()))
        {
            await run;
        }
        return null;
    }
}
