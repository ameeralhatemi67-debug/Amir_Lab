using System.IO;
using System.IO.Compression;
using Toolbox.Core.Actions;
using Toolbox.Core.Inputs;
using Toolbox.Core.Output;
using Toolbox.Windows.Editors;
using Toolbox.Windows.Wheel;

namespace Toolbox.Windows.Tests;

public sealed class FileSizeCopyTests
{
    [Fact]
    public async Task Text_and_unrecognised_files_can_be_resized_without_changing_the_payload()
    {
        using var files = new TempFiles();
        var source = files.PathOf("report.ppd");
        string text = string.Concat(Enumerable.Repeat("Page description and configuration\n", 2000));
        File.WriteAllText(source, text);
        var quick = WheelModels.QuickResize([FileProbe.Probe(source)]);
        Assert.Equal(CapabilityMap.Ids.ResizeFile, quick.ActionId);
        Assert.True(quick.Enabled);

        var archived = await FileSizeCopy.Make(source, 1024, allowZip: true, new OutputPolicy());
        Assert.Equal(".zip", Path.GetExtension(archived.Path));
        Assert.True(archived.Size <= 1024);
        using var zip = ZipFile.OpenRead(archived.Path);
        using var reader = new StreamReader(Assert.Single(zip.Entries).Open());
        Assert.Equal(text, reader.ReadToEnd());
        Assert.Equal(text, File.ReadAllText(source));
        var originalFormat = await FileSizeCopy.Make(source, 1024, allowZip: false, new OutputPolicy());
        Assert.Equal(".ppd", Path.GetExtension(originalFormat.Path));
        Assert.Equal(archived.Original, originalFormat.Size);
    }

    [Theory]
    [InlineData("report.docx", "word/document.xml")]
    [InlineData("slides.pptx", "ppt/presentation.xml")]
    public async Task Office_packages_retain_their_format_and_contents(string name, string entryName)
    {
        using var files = new TempFiles();
        string source = files.PathOf(name);
        string contents = "<root>" + new string('x', 60_000) + "</root>";
        using (var zip = ZipFile.Open(source, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry(entryName, CompressionLevel.NoCompression).Open());
            writer.Write(contents);
        }
        var output = await FileSizeCopy.Make(source, 2048, allowZip: true, new OutputPolicy());
        Assert.Equal(Path.GetExtension(name), Path.GetExtension(output.Path));
        Assert.InRange(output.Size, 1, 2048);
        using var copy = ZipFile.OpenRead(output.Path);
        using var reader = new StreamReader(Assert.Single(copy.Entries).Open());
        Assert.Equal(contents, reader.ReadToEnd());
    }

    [Fact]
    public async Task Picture_types_give_smaller_copies_and_say_what_was_done()
    {
        using var files = new TempFiles();
        foreach (var (name, expectedExtension) in new[] { ("photo.png", ".png"), ("photo.jpg", ".jpg"), ("photo.tif", ".tif"), ("photo.bmp", ".png") })
        {
            string source = files.PathOf(name);
            using (var photo = GrainyPhoto(480, 360))
            {
                if (name.EndsWith(".png")) photo.Pngsave(source);
                else if (name.EndsWith(".jpg")) photo.Jpegsave(source, q: 95);
                else if (name.EndsWith(".tif")) photo.Tiffsave(source);
                else Toolbox.Processing.Imaging.ImageEncoder.Save(photo, FileKind.Bmp, source, new Toolbox.Processing.Imaging.EncodeSettings());
            }
            long original = new FileInfo(source).Length;
            var result = await FileSizeCopy.Make(source, original / 3, allowZip: false, new OutputPolicy());
            Assert.True(result.Size < original, name);
            Assert.Equal(expectedExtension, Path.GetExtension(result.Path));
            Assert.False(string.IsNullOrWhiteSpace(result.Note), name);
            using var decoded = NetVips.Image.NewFromFile(result.Path);
            Assert.True(decoded.Width > 0);
        }
    }

    [Fact]
    public async Task A_failure_becomes_a_reason_in_the_note()
    {
        using var files = new TempFiles();
        string source = files.PathOf("broken.png");
        var bytes = new byte[5000];
        new Random(4).NextBytes(bytes);
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        File.WriteAllBytes(source, bytes);
        var result = await FileSizeCopy.Make(source, 1000, allowZip: false, new OutputPolicy());
        Assert.Equal(result.Original, result.Size);
        Assert.False(string.IsNullOrWhiteSpace(result.Note));
    }

    [Fact]
    public async Task A_wav_file_becomes_a_smaller_m4a_or_mp3_when_windows_can_encode_it()
    {
        using var files = new TempFiles();
        string source = files.PathOf("tone.wav");
        WriteSine(source, seconds: 6);
        long original = new FileInfo(source).Length;
        var result = await FileSizeCopy.Make(source, 120_000, allowZip: false, new OutputPolicy());
        if (result.Size == original && (result.Note?.Contains("Windows") ?? false)) return; // no AAC/MP3 encoder on this machine
        Assert.True(result.Size <= 120_000, result.Note);
        Assert.Contains(result.Format, new[] { ".m4a", ".mp3" });
        Assert.Contains("kbps", result.Note);
        var low = await FileSizeCopy.Make(source, 30_000, allowZip: false, new OutputPolicy());
        Assert.True(low.Size < result.Size, low.Note);
        Assert.Contains("kbps", low.Note);
    }

    private static NetVips.Image GrainyPhoto(int width, int height)
    {
        using var x = NetVips.Image.Xyz(width, height);
        using var noise = NetVips.Image.Gaussnoise(width, height, sigma: 18, mean: 128);
        using var r = x[0] * (255.0 / width) * 0.6 + noise * 0.4;
        using var g = x[1] * (255.0 / height) * 0.6 + noise * 0.4;
        using var b = (x[0] + x[1]) * (255.0 / (width + height)) * 0.6 + noise * 0.4;
        return r.Bandjoin(g, b).Cast(NetVips.Enums.BandFormat.Uchar).Copy(interpretation: NetVips.Enums.Interpretation.Srgb);
    }

    private static void WriteSine(string path, int seconds)
    {
        const int rate = 44100, channels = 2;
        int samples = rate * seconds;
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8); writer.Write(36 + samples * channels * 2); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)channels); writer.Write(rate);
        writer.Write(rate * channels * 2); writer.Write((short)(channels * 2)); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(samples * channels * 2);
        var random = new Random(1);
        for (int i = 0; i < samples; i++)
        {
            short v = (short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 9000 + random.Next(-1500, 1500));
            writer.Write(v); writer.Write(v);
        }
    }

    private sealed class TempFiles : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("amirlap-file-size-");
        public string PathOf(string name) => Path.Combine(_folder.FullName, name);
        public void Dispose() => _folder.Delete(recursive: true);
    }
}
