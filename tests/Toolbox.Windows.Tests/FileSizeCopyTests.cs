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

    private sealed class TempFiles : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("amirlap-file-size-");
        public string PathOf(string name) => Path.Combine(_folder.FullName, name);
        public void Dispose() => _folder.Delete(recursive: true);
    }
}
