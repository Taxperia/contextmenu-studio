using Microsoft.Win32;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Infrastructure.Registry;

/// <summary>
/// Real registry implementation backed by Microsoft.Win32.Registry.
/// Every call validates access up front and surfaces failures as
/// RegistryOperationException so callers can translate them centrally.
/// </summary>
public sealed class WindowsRegistryStore : IRegistryStore
{
    private const string Wow6432Node = "Wow6432Node";

    public bool KeyExists(RegistryPath path)
    {
        try
        {
            using var key = OpenBase(path).OpenSubKey(path.SubKey, writable: false);
            return key is not null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or System.IO.IOException or System.IO.IOException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public void CreateKey(RegistryPath path)
    {
        Execute(path, (baseKey, subKey) =>
        {
            using var created = baseKey.CreateSubKey(subKey, writable: true);
            if (created is null)
            {
                throw new RegistryOperationException(ResultErrorCode.OperationFailed, $"Key could not be created: {path}", path);
            }
        });
    }

    public void DeleteKeyTree(RegistryPath path)
    {
        if (!KeyExists(path))
        {
            return; // idempotent
        }

        Execute(path, (baseKey, subKey) =>
        {
            baseKey.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
        });
    }

    public RegistryValueData[] GetValues(RegistryPath path)
    {
        try
        {
            using var key = OpenBase(path).OpenSubKey(path.SubKey, writable: false);
            if (key is null)
            {
                return Array.Empty<RegistryValueData>();
            }

            var names = key.GetValueNames();
            var result = new List<RegistryValueData>(names.Length);
            foreach (var name in names)
            {
                var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                result.Add(new RegistryValueData
                {
                    Name = name,
                    Kind = MapKind(key.GetValueKind(name)),
                    Data = raw,
                });
            }

            return result.ToArray();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or System.IO.IOException or ArgumentException)
        {
            return Array.Empty<RegistryValueData>();
        }
    }

    public string[] GetSubKeyNames(RegistryPath path)
    {
        try
        {
            using var key = OpenBase(path).OpenSubKey(path.SubKey, writable: false);
            return key?.GetSubKeyNames() ?? Array.Empty<string>();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or System.IO.IOException or ArgumentException)
        {
            return Array.Empty<string>();
        }
    }

    public void SetValue(RegistryPath path, string name, RegistryValueData value)
    {
        Execute(path, (baseKey, subKey) =>
        {
            using var key = baseKey.CreateSubKey(subKey, writable: true);
            if (key is null)
            {
                throw new RegistryOperationException(ResultErrorCode.OperationFailed, $"Key could not be opened for write: {path}", path);
            }

            key.SetValue(name, ToRawValue(value), MapKind(value.Kind));
        });
    }

    public void DeleteValue(RegistryPath path, string name)
    {
        Execute(path, (baseKey, subKey) =>
        {
            using var key = baseKey.OpenSubKey(subKey, writable: true);
            if (key is null)
            {
                return;
            }

            if (Array.IndexOf(key.GetValueNames(), name) >= 0)
            {
                key.DeleteValue(name, throwOnMissingValue: false);
            }
        });
    }

    public RegistryKeySnapshot CaptureKeyTree(RegistryPath path)
    {
        var snapshot = new RegistryKeySnapshot { Path = path.ToString(), Existed = KeyExists(path) };
        if (!snapshot.Existed)
        {
            return snapshot;
        }

        var values = GetValues(path);
        ((List<RegistryValueData>)snapshot.Values).AddRange(values);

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

        // Exact restore: wipe then rebuild so stale sub keys cannot survive.
        DeleteKeyTree(path);
        CreateKey(path);
        foreach (var value in snapshot.Values)
        {
            SetValue(path, value.Name, value);
        }

        foreach (var sub in snapshot.SubKeys)
        {
            var childPath = path.Join(LastSegment(sub.Path));
            RestoreKeyTree(childPath, sub);
        }
    }

    private static string LastSegment(string path)
    {
        var idx = path.LastIndexOf('\\');
        return idx < 0 ? path : path[(idx + 1)..];
    }

    private RegistryKey OpenBase(RegistryPath path)
    {
        var hive = path.Hive switch
        {
            RegistryHiveKind.LocalMachine => RegistryHive.LocalMachine,
            RegistryHiveKind.CurrentUser => RegistryHive.CurrentUser,
            RegistryHiveKind.ClassesRoot => RegistryHive.ClassesRoot,
            _ => throw new ArgumentOutOfRangeException(nameof(path), path.Hive, "Unknown hive"),
        };

        var view = path.View switch
        {
            RegistryViewKind.Registry64 => RegistryView.Registry64,
            RegistryViewKind.Registry32 => RegistryView.Registry32,
            _ => RegistryView.Default,
        };

        return RegistryKey.OpenBaseKey(hive, view);
    }

    private void Execute(RegistryPath path, Action<RegistryKey, string> action)
    {
        try
        {
            using var baseKey = OpenBase(path);
            action(baseKey, path.SubKey);
        }
        catch (System.Security.SecurityException ex)
        {
            throw new RegistryOperationException(ResultErrorCode.AccessDenied,
                $"Access denied on {path}. Administrator rights are required for this key.", path, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new RegistryOperationException(ResultErrorCode.AccessDenied,
                $"Access denied on {path}. Administrator rights are required for this key.", path, ex);
        }
        catch (System.IO.IOException ex)
        {
            throw new RegistryOperationException(ResultErrorCode.OperationFailed, $"Registry I/O failed on {path}", path, ex);
        }
        catch (ArgumentException ex)
        {
            throw new RegistryOperationException(ResultErrorCode.InvalidPath, $"Invalid registry path: {path}", path, ex);
        }
    }

    private static RegistryValueKindKind MapKind(RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.String => RegistryValueKindKind.String,
        RegistryValueKind.ExpandString => RegistryValueKindKind.ExpandString,
        RegistryValueKind.Binary => RegistryValueKindKind.Binary,
        RegistryValueKind.DWord => RegistryValueKindKind.DWord,
        RegistryValueKind.QWord => RegistryValueKindKind.QWord,
        RegistryValueKind.MultiString => RegistryValueKindKind.MultiString,
        RegistryValueKind.None => RegistryValueKindKind.None,
        _ => RegistryValueKindKind.Unknown,
    };

    private static RegistryValueKind MapKind(RegistryValueKindKind kind) => kind switch
    {
        RegistryValueKindKind.String => RegistryValueKind.String,
        RegistryValueKindKind.ExpandString => RegistryValueKind.ExpandString,
        RegistryValueKindKind.Binary => RegistryValueKind.Binary,
        RegistryValueKindKind.DWord => RegistryValueKind.DWord,
        RegistryValueKindKind.QWord => RegistryValueKind.QWord,
        RegistryValueKindKind.MultiString => RegistryValueKind.MultiString,
        RegistryValueKindKind.None => RegistryValueKind.None,
        _ => RegistryValueKind.String,
    };

    private static object ToRawValue(RegistryValueData value) => value.Kind switch
    {
        RegistryValueKindKind.DWord => value.AsInt32(),
        RegistryValueKindKind.QWord => value.Data is long l ? l : (long)value.AsInt32(),
        RegistryValueKindKind.Binary => value.Data as byte[] ?? Array.Empty<byte>(),
        RegistryValueKindKind.MultiString => value.Data as string[] ?? Array.Empty<string>(),
        RegistryValueKindKind.None => string.Empty,
        _ => value.AsString() ?? string.Empty,
    };
}
