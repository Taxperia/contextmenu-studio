using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Infrastructure.Storage;

/// <summary>Undo/redo payload attached to every mutating operation.</summary>
public sealed class MutationPayload
{
    /// <summary>Key states captured before the change (restore target for undo).</summary>
    public List<RegistryKeySnapshot> Before { get; set; } = new();

    /// <summary>Key states captured after the change (restore target for redo).</summary>
    public List<RegistryKeySnapshot> After { get; set; } = new();

    /// <summary>File mutations (SendTo shortcuts) with byte level before/after state.</summary>
    public List<FileMutationRecord> Files { get; set; } = new();

    public static MutationPayload Empty => new();
}

public sealed class FileMutationRecord
{
    public string Path { get; set; } = string.Empty;

    /// <summary>Bytes before the change; null when the file did not exist.</summary>
    public byte[]? Before { get; set; }

    /// <summary>Bytes after the change; null when the file was deleted.</summary>
    public byte[]? After { get; set; }
}

/// <summary>Applies MutationPayload state transitions through IRegistryStore and the file system.</summary>
public sealed class MutationApplier
{
    private readonly IRegistryStore _registry;

    public MutationApplier(IRegistryStore registry)
    {
        _registry = registry;
    }

    /// <summary>Restores every registry key and file to the given snapshot state.</summary>
    public OperationResult Apply(MutationPayload payload)
    {
        var failures = new List<string>();

        foreach (var key in payload.Before)
        {
            try
            {
                var path = RegistryPath.TryParse(key.Path);
                if (path is null)
                {
                    failures.Add($"Invalid path: {key.Path}");
                    continue;
                }

                _registry.RestoreKeyTree(path, key);
            }
            catch (RegistryOperationException ex)
            {
                failures.Add($"{key.Path}: {ex.Message}");
            }
        }

        foreach (var file in payload.Files)
        {
            try
            {
                if (file.Before is not null)
                {
                    File.WriteAllBytes(file.Path, file.Before);
                }
                else if (file.After is not null)
                {
                    // Undo of a creation = delete.
                    if (File.Exists(file.Path))
                    {
                        File.Delete(file.Path);
                    }
                }
            }
            catch (IOException ex)
            {
                failures.Add($"{file.Path}: {ex.Message}");
            }
        }

        return failures.Count == 0
            ? OperationResult.Ok()
            : OperationResult.Fail(ResultErrorCode.RestoreFailed,
                "Some items could not be restored.", string.Join("; ", failures));
    }
}
