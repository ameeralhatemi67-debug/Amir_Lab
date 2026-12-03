using System.Text.Json.Nodes;
using Toolbox.Core.Settings;

namespace Toolbox.Core.Tests;

public sealed class SettingsTransferTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"amirlap-transfer-{Guid.NewGuid():N}");
    private string Recipes => Path.Combine(_root, "recipes");
    private string Presets => Path.Combine(_root, "presets");
    private string SettingsFile => Path.Combine(_root, "settings.json");

    public SettingsTransferTests()
    {
        Directory.CreateDirectory(Recipes);
        Directory.CreateDirectory(Presets);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static AppSettings Sample()
    {
        var s = new AppSettings { Theme = "dark", Accent = "teal", Language = "ar", JpegQuality = 77, ShortcutSheetShortcut = "Ctrl+Alt+K" };
        s.EditTool("longshot").Enabled = false;
        s.EditTool("fileToolbox").Shortcuts["x"] = "Ctrl+Alt+Y";
        s.Longshot.Format = "jpg";
        s.Longshot.ImageLimitWidth = 1600;
        s.Longshot.VideoLimitWidth = 1280;
        s.HomeWindow = new HomeWindowSettings { Left = 10, Top = 20, Width = 900, Height = 700, Page = "general" };
        return s;
    }

    private void WriteRecipe(string name, string body = "{\"id\":\"r1\",\"name\":\"Mine\",\"steps\":[]}") => File.WriteAllText(Path.Combine(Recipes, name), body);

    [Fact]
    public void Round_trips_settings_recipes_and_brand_styles()
    {
        WriteRecipe("r1.json");
        File.WriteAllText(Path.Combine(Recipes, "_builtin-pins.state"), "{\"quick\":true}");
        File.WriteAllText(Path.Combine(Presets, "brand-acme.json"), "{\"id\":\"acme\",\"name\":\"Acme\"}");

        var text = SettingsTransfer.Export(Sample(), Recipes, Presets);
        var package = SettingsTransfer.Read(text);

        Assert.Equal(SettingsTransfer.CurrentVersion, package.Version);
        Assert.Equal("dark", package.Settings.Theme);
        Assert.Equal("teal", package.Settings.Accent);
        Assert.Equal(77, package.Settings.JpegQuality);
        Assert.Equal("Ctrl+Alt+K", package.Settings.ShortcutSheetShortcut);
        Assert.False(package.Settings.Tool("longshot").Enabled);
        Assert.Equal("Ctrl+Alt+Y", package.Settings.Tool("fileToolbox").Shortcuts["x"]);
        Assert.Equal("jpg", package.Settings.Longshot.Format);
        Assert.Equal(1600, package.Settings.Longshot.ImageLimitWidth);
        Assert.Equal(1280, package.Settings.Longshot.VideoLimitWidth);
        Assert.Equal(2, package.Recipes.Count);
        Assert.Single(package.BrandStyles);
    }

    [Fact]
    public void Never_exports_history_chats_logs_or_the_window_place()
    {
        File.WriteAllText(Path.Combine(_root, "history.jsonl"), "{\"secret\":\"history\"}\n");
        Directory.CreateDirectory(Path.Combine(_root, "pulse", "chats"));
        File.WriteAllText(Path.Combine(_root, "pulse", "chats", "chat.json"), "{\"secret\":\"chat\"}");
        var text = SettingsTransfer.Export(Sample(), Recipes, Presets);
        Assert.DoesNotContain("secret", text);
        var package = SettingsTransfer.Read(text);
        Assert.Null(package.Settings.HomeWindow.Width);
        Assert.Null(package.Settings.HomeWindow.Page);
    }

    [Fact]
    public void A_newer_file_is_refused_with_a_clear_message()
    {
        var node = JsonNode.Parse(SettingsTransfer.Export(new AppSettings(), Recipes, Presets))!;
        node["version"] = SettingsTransfer.CurrentVersion + 1;
        var ex = Assert.Throws<SettingsTransferException>(() => SettingsTransfer.Read(node.ToJsonString()));
        Assert.Equal(TransferProblem.TooNew, ex.Problem);
        Assert.Contains("newer", ex.Message);
        Assert.Contains("Update", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json at all")]
    [InlineData("{\"kind\":\"imp-lab-settings\",\"version\":1,")]
    public void A_corrupt_file_is_refused(string text)
    {
        var ex = Assert.Throws<SettingsTransferException>(() => SettingsTransfer.Read(text));
        Assert.Equal(TransferProblem.Unreadable, ex.Problem);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[1,2]")]
    [InlineData("{\"theme\":\"dark\"}")] // a bare settings.json is not an export
    [InlineData("{\"kind\":\"imp-lab-settings\",\"version\":1}")]
    [InlineData("{\"kind\":\"imp-lab-settings\",\"settings\":{}}")]
    public void A_file_that_is_not_an_export_is_refused(string text)
    {
        var ex = Assert.Throws<SettingsTransferException>(() => SettingsTransfer.Read(text));
        Assert.Equal(TransferProblem.NotOurs, ex.Problem);
    }

    [Fact]
    public void Preview_counts_what_changes_by_area()
    {
        WriteRecipe("keep.json");
        WriteRecipe("clash.json");
        File.WriteAllText(Path.Combine(Presets, "brand-old.json"), "{\"id\":\"old\"}");

        // The file comes from another computer: two recipes (one also here), one brand style (also here), one new.
        var other = Path.Combine(_root, "other");
        Directory.CreateDirectory(Path.Combine(other, "r"));
        Directory.CreateDirectory(Path.Combine(other, "p"));
        File.WriteAllText(Path.Combine(other, "r", "clash.json"), "{\"id\":\"clash\"}");
        File.WriteAllText(Path.Combine(other, "r", "fresh.json"), "{\"id\":\"fresh\"}");
        File.WriteAllText(Path.Combine(other, "p", "brand-old.json"), "{\"id\":\"old\",\"name\":\"Changed\"}");
        File.WriteAllText(Path.Combine(other, "p", "brand-new.json"), "{\"id\":\"new\"}");
        var package = SettingsTransfer.Read(SettingsTransfer.Export(Sample(), Path.Combine(other, "r"), Path.Combine(other, "p")));

        var preview = SettingsTransfer.Preview(package, new AppSettings(), Recipes, Presets);
        Assert.Equal(1, preview.RecipesNew);
        Assert.Equal(1, preview.RecipesReplaced);
        Assert.Equal(1, preview.BrandStylesNew);
        Assert.Equal(1, preview.BrandStylesReplaced);
        // theme, accent, language, jpeg quality, sheet shortcut, longshot off, one shortcut, longshot format, two width limits
        Assert.Equal(10, preview.SettingsChanged);
        Assert.False(preview.IsEmpty);
    }

    [Fact]
    public void Importing_the_same_settings_changes_nothing()
    {
        var settings = Sample();
        var package = SettingsTransfer.Read(SettingsTransfer.Export(settings, Recipes, Presets));
        Assert.Equal(0, SettingsTransfer.Preview(package, settings, Recipes, Presets).SettingsChanged);
    }

    [Fact]
    public void Apply_backs_up_first_then_writes_settings_recipes_and_brand_styles()
    {
        var store = new SettingsStore(SettingsFile);
        var before = store.Current.Clone();
        before.Theme = "light";
        before.StartWithWindows = true;
        before.HomeWindow = new HomeWindowSettings { Width = 640, Page = "about" };
        store.Save(before);
        WriteRecipe("mine.json");
        int changes = 0;
        store.Changed += _ => changes++;

        var other = Path.Combine(_root, "other");
        Directory.CreateDirectory(Path.Combine(other, "r"));
        File.WriteAllText(Path.Combine(other, "r", "theirs.json"), "{\"id\":\"theirs\"}");
        var package = SettingsTransfer.Read(SettingsTransfer.Export(Sample(), Path.Combine(other, "r"), Path.Combine(other, "p")));

        var backup = SettingsTransfer.Apply(package, store, Recipes, Presets);

        // Applied and reloaded.
        Assert.Equal("dark", store.Current.Theme);
        Assert.Equal("ar", store.Current.Language);
        Assert.Equal(1, changes);
        Assert.True(File.Exists(Path.Combine(Recipes, "theirs.json")));
        Assert.True(File.Exists(Path.Combine(Recipes, "mine.json"))); // nothing is deleted
        // This computer's own things stay.
        Assert.True(store.Current.StartWithWindows);
        Assert.Equal(640, store.Current.HomeWindow.Width);
        Assert.Equal("about", store.Current.HomeWindow.Page);
        // The saved file is what was applied.
        Assert.Equal("dark", new SettingsStore(SettingsFile).Current.Theme);

        // The backup sits next to the settings and holds what was there before: it imports back.
        Assert.Equal(_root, Path.GetDirectoryName(backup));
        var restored = SettingsTransfer.Read(File.ReadAllText(backup));
        Assert.Equal("light", restored.Settings.Theme);
        Assert.Contains("mine.json", restored.Recipes.Keys);
        Assert.DoesNotContain("theirs.json", restored.Recipes.Keys);
    }

    [Fact]
    public void Only_the_last_few_backups_are_kept()
    {
        var store = new SettingsStore(SettingsFile);
        var package = SettingsTransfer.Read(SettingsTransfer.Export(Sample(), Recipes, Presets));
        for (int i = 0; i < 8; i++) SettingsTransfer.Apply(package, store, Recipes, Presets);
        Assert.Equal(5, Directory.GetFiles(_root, "settings.backup-*.json").Length);
    }

    [Fact]
    public void File_names_that_could_escape_the_folder_are_ignored()
    {
        var node = JsonNode.Parse(SettingsTransfer.Export(new AppSettings(), Recipes, Presets))!;
        node["recipes"] = new JsonObject
        {
            ["..\\evil.json"] = new JsonObject(),
            ["sub/evil.json"] = new JsonObject(),
            ["fine.json"] = new JsonObject { ["id"] = "fine" },
            ["notes.txt"] = new JsonObject(),
        };
        node["brandStyles"] = new JsonObject { ["brand-ok.json"] = new JsonObject(), ["other.json"] = new JsonObject() };
        var package = SettingsTransfer.Read(node.ToJsonString());
        Assert.Equal(["fine.json"], package.Recipes.Keys.ToArray());
        Assert.Equal(["brand-ok.json"], package.BrandStyles.Keys.ToArray());
    }

    [Fact]
    public void Export_to_file_writes_a_readable_file()
    {
        var path = Path.Combine(_root, "export.json");
        SettingsTransfer.ExportToFile(path, Sample(), Recipes, Presets);
        Assert.False(File.Exists(path + ".tmp"));
        Assert.Equal("dark", SettingsTransfer.Read(File.ReadAllText(path)).Settings.Theme);
    }
}
