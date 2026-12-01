using System.IO;

namespace ContextMenuStudio.Infrastructure.Registry;

/// <summary>Extracts the executable/file portion from a raw command line string.</summary>
public static class CommandTargetResolver
{
    public static string? Resolve(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var expanded = Environment.ExpandEnvironmentVariables(command.Trim());
        var candidate = ExtractFirstToken(expanded, out var remainder);
        if (candidate is null)
        {
            return null;
        }

        var resolved = FindExistingPath(candidate);
        if (resolved is not null)
        {
            return resolved;
        }

        // Some verbs rely on PATH resolution (e.g. "cmd /c ...", "python ...").
        if (LooksLikeExecutable(candidate))
        {
            return candidate;
        }

        // The first token may itself be a directory; nothing resolvable.
        return ExtractWindowsAppAlias(candidate) ?? (LooksLikeExecutable(candidate) ? candidate : null);
    }

    private static string? ExtractFirstToken(string line, out string remainder)
    {
        line = line.TrimStart();
        remainder = string.Empty;
        if (line.Length == 0)
        {
            return null;
        }

        if (line[0] == '"')
        {
            var end = line.IndexOf('"', 1);
            if (end < 0)
            {
                remainder = string.Empty;
                return line.Trim('"');
            }

            remainder = line[(end + 1)..].Trim();
            return line[1..end];
        }

        var space = line.IndexOfAny(new[] { ' ', '\t' });
        if (space < 0)
        {
            return line;
        }

        remainder = line[space..].Trim();
        return line[..space];
    }

    /// <summary>Handles "C:\dir\a,b.exe" style tokens where a quoteless path contains spaces.</summary>
    private static string? FindExistingPath(string candidate)
    {
        if (File.Exists(candidate))
        {
            return Path.GetFullPath(candidate);
        }

        // Progressive fallback for unquoted paths with spaces.
        if (!candidate.Contains(' '))
        {
            return null;
        }

        var parts = candidate.Split(' ');
        for (var take = parts.Length - 1; take >= 1; take--)
        {
            var joined = string.Join(' ', parts[..take]);
            if (File.Exists(joined))
            {
                return Path.GetFullPath(joined);
            }
        }

        return null;
    }

    /// <summary>Resolves "ms-resource:..." / shell: aliases to their friendly prefix, or null.</summary>
    private static string? ExtractWindowsAppAlias(string candidate) =>
        candidate.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) ? candidate : null;

    private static bool LooksLikeExecutable(string candidate)
    {
        if (candidate.Contains(':') || candidate.StartsWith('\\') || candidate.StartsWith('/'))
        {
            return true;
        }

        return Path.HasExtension(candidate);
    }
}
