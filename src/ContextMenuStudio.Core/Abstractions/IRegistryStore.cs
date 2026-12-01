using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Core.Abstractions;

/// <summary>
/// View/hive aware registry abstraction. Every registry access in the app goes through this
/// interface so tests can run against an in-memory implementation instead of the real registry.
/// Implementations throw RegistryOperationException on failure; callers translate centrally.
/// </summary>
public interface IRegistryStore
{
    bool KeyExists(RegistryPath path);

    void CreateKey(RegistryPath path);

    /// <summary>Recursively deletes a key. Missing keys are a no-op (idempotent).</summary>
    void DeleteKeyTree(RegistryPath path);

    RegistryValueData[] GetValues(RegistryPath path);

    string[] GetSubKeyNames(RegistryPath path);

    void SetValue(RegistryPath path, string name, RegistryValueData value);

    void DeleteValue(RegistryPath path, string name);

    /// <summary>Recursive read used for backups and for delete-before-restore semantics.</summary>
    RegistryKeySnapshot CaptureKeyTree(RegistryPath path);

    /// <summary>Exact restore: recreates the tree and removes anything that is not in the snapshot.</summary>
    void RestoreKeyTree(RegistryPath path, RegistryKeySnapshot snapshot);
}

/// <summary>Reports scanning/analysis progress in percent (0-100) with a status text.</summary>
public interface IProgressSink
{
    void Report(int percent, string status);

    CancellationToken CancellationToken { get; }
}

public sealed class NullProgressSink : IProgressSink
{
    public static readonly NullProgressSink Instance = new();
    public CancellationToken CancellationToken { get; } = CancellationToken.None;
    public void Report(int percent, string status) { }
}
