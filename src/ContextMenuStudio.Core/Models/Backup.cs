namespace ContextMenuStudio.Core.Models;

/// <summary>Full state of a registry key (values + recursive children) captured for restore.</summary>
public sealed class RegistryKeySnapshot
{
    /// <summary>Fully qualified path like HKCU\Software\Classes\*\shell\cms_x.</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>False when the key did not exist at capture time (undo then deletes it).</summary>
    public bool Existed { get; init; } = true;

    public List<RegistryValueData> Values { get; init; } = new();

    public List<RegistryKeySnapshot> SubKeys { get; init; } = new();
}

/// <summary>A SendTo shortcut captured as raw bytes.</summary>
public sealed class FileSnapshot
{
    public string Path { get; init; } = string.Empty;
    public byte[] Content { get; init; } = Array.Empty<byte>();
}

/// <summary>A restorable point-in-time copy of exactly the keys/files an operation touched.</summary>
public sealed record BackupSnapshot
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;

    public string ApplicationVersion { get; init; } = string.Empty;

    public BackupReason Reason { get; init; } = BackupReason.BeforeChange;

    /// <summary>What triggered this backup, shown to the user.</summary>
    public string Description { get; init; } = string.Empty;

    public List<RegistryKeySnapshot> RegistryKeys { get; init; } = new();

    public List<FileSnapshot> Files { get; init; } = new();

    /// <summary>SHA-256 over canonicalized JSON; verified before restore.</summary>
    public string Checksum { get; set; } = string.Empty;
}

/// <summary>Metadata row for the backup history list (full snapshots stay on disk as JSON).</summary>
public sealed class BackupInfo
{
    public string Id { get; init; } = string.Empty;
    public DateTime CreatedUtc { get; init; }
    public BackupReason Reason { get; init; }
    public string Description { get; init; } = string.Empty;
    public int RegistryKeyCount { get; init; }
    public int FileCount { get; init; }
    public long SizeBytes { get; init; }
    public string FileName { get; init; } = string.Empty;
    public string Checksum { get; init; } = string.Empty;
}
