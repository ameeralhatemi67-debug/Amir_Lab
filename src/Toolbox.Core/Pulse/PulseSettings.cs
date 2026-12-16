namespace Toolbox.Core.Pulse;

/// <summary>Pulse (the edge dock): where it sits, how it shows, which tiles it holds.</summary>
public sealed class PulseSettings
{
    /// <summary>left, right, top or bottom.</summary>
    public string Edge { get; set; } = "right";

    /// <summary>Where the middle of the dock sits along its edge, from 0 (start) to 1 (end).</summary>
    public double Position { get; set; } = 0.5;

    /// <summary>S, M or L.</summary>
    public string Size { get; set; } = "M";

    /// <summary>
    /// always, slide (slides away, a thin line stays; hovering it brings the dock back), fade (fades
    /// when not used) or tap (slides away like slide, but only a click on the line brings it back).
    /// </summary>
    public string Show { get; set; } = "always";

    /// <summary>main (the main screen) or pointer (the screen the pointer was on when Pulse started).</summary>
    public string Screen { get; set; } = "main";

    /// <summary>A point ("x,y" in pixels) on the screen the user dragged the dock to; null means the main screen.</summary>
    public string? MonitorPoint { get; set; }

    public bool HideInFullScreen { get; set; } = true;

    /// <summary>Id of the tile set in use.</summary>
    public string CurrentSet { get; set; } = "work";

    public List<PulseTileSet> Sets { get; set; } = DefaultSets();

    /// <summary>A light around Claude's ring for what Claude Code is doing.</summary>
    public bool ShowClaudeStatus { get; set; } = true;

    /// <summary>Clicking Claude while a session waits for an answer brings that session's window forward.</summary>
    public bool JumpToTerminal { get; set; } = true;

    public bool ReadCodex { get; set; } = true;

    /// <summary>Share used (percent) at which a quiet warning appears; 0 turns warnings off.</summary>
    public int WarnAt { get; set; } = 80;

    /// <summary>Keeps a small record of the PC's busiest apps every ten seconds, for the PC panel's Earlier tab.</summary>
    public bool RecordPc { get; set; } = true;

    /// <summary>Flags apps that do too much (Pulse › PC), kept a year.</summary>
    public bool FlagPc { get; set; } = true;

    /// <summary>A note when memory runs short or an app keeps growing (not in full screen).</summary>
    public bool FlagNotes { get; set; } = true;

    /// <summary>Apps the owner chose not to flag.</summary>
    public List<string> FlagIgnore { get; set; } = [];

    /// <summary>A note when a Claude Code task that took over a minute finishes.</summary>
    public bool NotifyFinished { get; set; } = true;

    /// <summary>The Folder tile's folder (null: Downloads).</summary>
    public string? FolderPath { get; set; }

    /// <summary>The "App or website" tile's target: a file, program or web address.</summary>
    public string? LinkTarget { get; set; }

    public int TimerMinutes { get; set; } = 25;

    /// <summary>
    /// The Colour picker tile: basic (a click copies the HEX code, as before) or pro (a click copies
    /// <see cref="ColourCopy"/> and opens the colour window: codes, steps, contrast, history).
    /// </summary>
    public string ColourMode { get; set; } = "basic";

    /// <summary>The code a pick copies in Pro mode (one of <see cref="Colours.Formats"/>).</summary>
    public string ColourCopy { get; set; } = Colours.Hex;

    /// <summary>How many recent picks the colour window keeps (10–30).</summary>
    public int ColourHistorySize { get; set; } = Colours.HistoryMin;

    /// <summary>Recent picks as "#RRGGBB", newest first (kept in both modes).</summary>
    public List<string> ColourHistory { get; set; } = [];

    /// <summary>Colours the user saved; they stay when the history moves on.</summary>
    public List<string> ColourSaved { get; set; } = [];

    /// <summary>Claude Code's program, when the user chose one (otherwise Pulse finds it).</summary>
    public string? ClaudeProgram { get; set; }

    /// <summary>Codex's program, when the user chose one (otherwise Pulse finds it).</summary>
    public string? CodexProgram { get; set; }

    /// <summary>Pulse Notes: the vault folder, the daily templates, normal notes and nudges.</summary>
    public Notes.PulseNotesSettings Notes { get; set; } = new();

    /// <summary>The Note tile was added to the Work set once (Pulse Notes); after that the user decides.</summary>
    public bool NotesTileAdded { get; set; }

    /// <summary>
    /// Adds the Note tile, once, to the Work set right after Chats (or at its end) when it isn't
    /// there. True when anything changed.
    /// </summary>
    public bool AddNotesTileOnce()
    {
        if (NotesTileAdded) return false;
        NotesTileAdded = true;
        var work = Sets.FirstOrDefault(s => s.Id == "work");
        if (work is null || work.Tiles.Contains(PulseTiles.Note)) return true;
        int at = work.Tiles.IndexOf(PulseTiles.Chats);
        if (at < 0) at = work.Tiles.IndexOf(PulseTiles.Codex);
        if (at < 0) work.Tiles.Add(PulseTiles.Note);
        else work.Tiles.Insert(at + 1, PulseTiles.Note);
        return true;
    }

    /// <summary>The Chats tile was added to the sets once (0.7.0); after that the user decides.</summary>
    public bool ChatsTileAdded { get; set; }

    /// <summary>
    /// Adds the Chats tile, once, right after Codex (or Claude) in every set that has one of them.
    /// True when anything changed.
    /// </summary>
    public bool AddChatsTileOnce()
    {
        if (ChatsTileAdded) return false;
        ChatsTileAdded = true;
        foreach (var set in Sets)
        {
            if (set.Tiles.Contains(PulseTiles.Chats)) continue;
            int at = set.Tiles.IndexOf(PulseTiles.Codex);
            if (at < 0) at = set.Tiles.IndexOf(PulseTiles.Claude);
            if (at >= 0) set.Tiles.Insert(at + 1, PulseTiles.Chats);
        }
        return true;
    }

    /// <summary>The Sound tile (Imp Studio) was added to the sets once (0.8.0); after that the user decides.</summary>
    public bool SoundTileAdded { get; set; }

    /// <summary>
    /// Adds the Sound tile, once, right after Longshot in every set that has it (or at the end of
    /// the first set when none has). True when anything changed.
    /// </summary>
    public bool AddSoundTileOnce()
    {
        if (SoundTileAdded) return false;
        SoundTileAdded = true;
        if (Sets.Count == 0) return true; // the default sets already hold it
        bool added = false;
        foreach (var set in Sets)
        {
            if (set.Tiles.Contains(PulseTiles.Sound)) { added = true; continue; }
            int at = set.Tiles.IndexOf(PulseTiles.Longshot);
            if (at < 0) continue;
            set.Tiles.Insert(at + 1, PulseTiles.Sound);
            added = true;
        }
        if (!added) Sets[0].Tiles.Add(PulseTiles.Sound);
        return true;
    }

    public static List<PulseTileSet> DefaultSets() =>
    [
        new() { Id = "work", Tiles = [PulseTiles.Claude, PulseTiles.Codex, PulseTiles.Chats, PulseTiles.ChatGpt, PulseTiles.Longshot, PulseTiles.Sound, PulseTiles.Toolbox] },
        new() { Id = "study", Tiles = [PulseTiles.Claude, PulseTiles.ChatGpt, PulseTiles.Timer, PulseTiles.Note, PulseTiles.Folder] },
    ];

    /// <summary>The set in use (the first one when the stored id is unknown).</summary>
    public PulseTileSet Active
    {
        get
        {
            if (Sets.Count == 0) Sets = DefaultSets();
            return Sets.FirstOrDefault(s => string.Equals(s.Id, CurrentSet, StringComparison.OrdinalIgnoreCase)) ?? Sets[0];
        }
    }

    /// <summary>The active set's tiles, known ones only, each once.</summary>
    public IReadOnlyList<string> ActiveTiles => PulseTiles.Clean(Active.Tiles);

    /// <summary>The tile size factor for <see cref="Size"/>.</summary>
    public static double ScaleOf(string size) => size?.ToUpperInvariant() switch { "S" => 0.8, "L" => 1.25, _ => 1.0 };

    /// <summary>The size whose factor is nearest (resizing by dragging snaps to these).</summary>
    public static string SizeNearest(double scale) => scale < 0.9 ? "S" : scale < 1.125 ? "M" : "L";
}

/// <summary>A named list of tiles (the user switches between sets).</summary>
public sealed class PulseTileSet
{
    /// <summary>work, study, or set3, set4... for sets the user adds.</summary>
    public string Id { get; set; } = "work";

    public List<string> Tiles { get; set; } = [];
}

/// <summary>The tiles Pulse knows.</summary>
public static class PulseTiles
{
    public const string Claude = "claude";
    public const string Codex = "codex";
    public const string Chats = "chats";
    public const string ChatGpt = "chatgpt";
    public const string Longshot = "longshot";
    public const string Toolbox = "toolbox";
    public const string Holder = "holder";
    public const string Timer = "timer";
    public const string Note = "note";
    public const string Colour = "colour";
    public const string Folder = "folder";
    public const string Link = "link";
    public const string System = "system";

    /// <summary>Imp Studio: the volume of everything as a ring, the wheel changes it, the card is a quick mixer.</summary>
    public const string Sound = "sound";

    /// <summary>Every tile, in the order the gallery offers them.</summary>
    public static readonly IReadOnlyList<string> All = [Claude, Codex, Chats, ChatGpt, Longshot, Sound, Toolbox, Holder, Timer, Note, Colour, Folder, Link, System];

    /// <summary>Tiles that show a usage ring.</summary>
    public static bool HasRing(string id) => id is Claude or Codex or System;

    /// <summary>Tiles that draw a ring without being usage tiles (no separator after them).</summary>
    public static bool HasOwnRing(string id) => id is Timer or Sound or Note;

    public static IReadOnlyList<string> Clean(IEnumerable<string>? tiles) =>
        (tiles ?? []).Where(t => All.Contains(t)).Distinct().ToList();

    /// <summary>Moves a tile one place earlier (-1) or later (+1).</summary>
    public static List<string> Move(IReadOnlyList<string> tiles, string id, int step)
    {
        var list = tiles.ToList();
        int i = list.IndexOf(id), j = i + step;
        if (i < 0 || j < 0 || j >= list.Count) return list;
        (list[i], list[j]) = (list[j], list[i]);
        return list;
    }
}
