namespace Toolbox.Core.Holder;

/// <summary>One file or folder the Holder keeps a reference to. Nothing is copied: the file stays where it is.</summary>
public sealed class HolderItem
{
    public string Path { get; set; } = "";

    /// <summary>The volume's serial number as hex; empty when the file system gives no identity (network, exFAT).</summary>
    public string VolumeSerial { get; set; } = "";

    /// <summary>The 128-bit file ID as hex; empty when there is none.</summary>
    public string FileId { get; set; } = "";

    public bool IsFolder { get; set; }

    public long SizeAtAdd { get; set; }

    public DateTime ModifiedAtAdd { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    /// <summary>A line the owner wrote about this file.</summary>
    public string? Note { get; set; }

    /// <summary>Colour tags: keys from <see cref="HolderTagColours"/>.</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>"Valid to": the day the file stops being valid (a visa, a contract).</summary>
    public DateOnly? Expires { get; set; }

    /// <summary>The last day the expiry reminder was shown for this file (one reminder per file per day).</summary>
    public DateOnly? RemindedOn { get; set; }

    public bool HasIdentity => VolumeSerial.Length > 0 && FileId.Length > 0;
}

public sealed class HolderSet
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "";

    public List<HolderItem> Items { get; set; } = [];
}

/// <summary>The whole of holder.json.</summary>
public sealed class HolderData
{
    public const int CurrentVersion = 1;

    public int V { get; set; } = CurrentVersion;

    public List<HolderSet> Sets { get; set; } = [];

    /// <summary>The id of the set the panel shows and dropped files go to.</summary>
    public string? Current { get; set; }
}

public enum HolderStatus
{
    Ok,

    /// <summary>There, but its size or modified time differ from when it was added.</summary>
    Changed,

    Missing,
}

/// <summary>What a reference points at right now.</summary>
public readonly record struct HolderState(HolderStatus Status, bool PathChanged, long Size, DateTime ModifiedUtc);

/// <summary>A file's identity on its volume (survives rename and move within the volume).</summary>
public readonly record struct FileIdentity(string VolumeSerial, string FileId);

public interface IFileIdentity
{
    /// <summary>The identity of an existing file or folder, or null when the file system has none (or it cannot be read).</summary>
    FileIdentity? Read(string path);

    /// <summary>Where the file with this identity is now, on the volume of <paramref name="hintPath"/>; null when it is not found.</summary>
    string? PathFor(FileIdentity id, string hintPath);
}

/// <summary>For file systems and tests without identities: everything is followed by path only.</summary>
public sealed class NoFileIdentity : IFileIdentity
{
    public FileIdentity? Read(string path) => null;

    public string? PathFor(FileIdentity id, string hintPath) => null;
}
