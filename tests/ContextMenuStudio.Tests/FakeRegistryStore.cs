using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Tests;

/// <summary>
/// In-memory registry used by all unit tests. Implements the exact hive/view
/// semantics the real store uses, without touching the machine registry.
/// </summary>
public sealed class FakeRegistryStore : IRegistryStore
{
    private sealed class Node
    {
        public Dictionary<string, RegistryValueData> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Node> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly Dictionary<string, Node> _roots = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HKLM"] = new Node(),
        ["HKCU"] = new Node(),
        ["HKCR"] = new Node(),
    };

    private static (string Root, string Sub) Split(RegistryPath path)
    {
        var root = path.Hive switch
        {
            RegistryHiveKind.LocalMachine => "HKLM",
            RegistryHiveKind.CurrentUser => "HKCU",
            RegistryHiveKind.ClassesRoot => "HKCR",
            _ => throw new ArgumentOutOfRangeException(nameof(path)),
        };
        return (root, path.SubKey);
    }

    private Node? Find(RegistryPath path)
    {
        var (root, sub) = Split(path);
        if (!_roots.TryGetValue(root, out var node))
        {
            return null;
        }

        if (sub.Length == 0)
        {
            return node;
        }

        foreach (var segment in sub.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!node.Children.TryGetValue(segment, out node!))
            {
                return null;
            }
        }

        return node;
    }

    private Node FindOrCreate(RegistryPath path)
    {
        var (root, sub) = Split(path);
        var node = _roots[root];
        if (sub.Length == 0)
        {
            return node;
        }

        foreach (var segment in sub.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!node.Children.TryGetValue(segment, out var child))
            {
                child = new Node();
                node.Children[segment] = child;
            }
            node = child;
        }

        return node;
    }

    public bool KeyExists(RegistryPath path) => Find(path) is not null;

    public void CreateKey(RegistryPath path) => _ = FindOrCreate(path);

    public void DeleteKeyTree(RegistryPath path)
    {
        var (root, sub) = Split(path);
        if (sub.Length == 0)
        {
            return;
        }

        var segments = sub.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var parent = _roots[root];
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (!parent.Children.TryGetValue(segments[i], out parent!))
            {
                return;
            }
        }

        parent.Children.Remove(segments[^1]);
    }

    public RegistryValueData[] GetValues(RegistryPath path)
    {
        var node = Find(path);
        return node is null
            ? Array.Empty<RegistryValueData>()
            : node.Values.Values.ToArray();
    }

    public string[] GetSubKeyNames(RegistryPath path)
    {
        var node = Find(path);
        return node is null ? Array.Empty<string>() : node.Children.Keys.ToArray();
    }

    public void SetValue(RegistryPath path, string name, RegistryValueData value)
    {
        var node = FindOrCreate(path);
        node.Values[name] = value;
    }

    public void DeleteValue(RegistryPath path, string name)
    {
        Find(path)?.Values.Remove(name);
    }

    public RegistryKeySnapshot CaptureKeyTree(RegistryPath path)
    {
        var snapshot = new RegistryKeySnapshot { Path = path.ToString(), Existed = KeyExists(path) };
        if (!snapshot.Existed)
        {
            return snapshot;
        }

        foreach (var value in GetValues(path))
        {
            ((List<RegistryValueData>)snapshot.Values).Add(value);
        }

        foreach (var sub in GetSubKeyNames(path))
        {
            var child = CaptureKeyTree(path.Join(sub));
            ((List<RegistryKeySnapshot>)snapshot.SubKeys).Add(child);
        }

        return snapshot;
    }

    public void RestoreKeyTree(RegistryPath path, RegistryKeySnapshot snapshot)
    {
        if (!snapshot.Existed)
        {
            DeleteKeyTree(path);
            return;
        }

        DeleteKeyTree(path);
        CreateKey(path);
        foreach (var value in snapshot.Values)
        {
            SetValue(path, value.Name, value);
        }

        foreach (var sub in snapshot.SubKeys)
        {
            var name = sub.Path[(sub.Path.LastIndexOf('\\') + 1)..];
            RestoreKeyTree(path.Join(name), sub);
        }
    }
}
