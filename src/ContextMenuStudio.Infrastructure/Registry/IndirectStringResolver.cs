using System.Runtime.InteropServices;
using System.Text;

namespace ContextMenuStudio.Infrastructure.Registry;

/// <summary>
/// Resolves indirect strings documented by the shell, e.g.
/// "@%SystemRoot%\system32\shell32.dll,-30553" into localized display text.
/// Uses the documented shlwapi.SHLoadIndirectString API.
/// </summary>
public static class IndirectStringResolver
{
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string pszSource, StringBuilder pszOutBuf, int cchOutBuf, IntPtr ppvReserved);

    /// <summary>Returns the resolved string or the input when it is not an indirect string / cannot resolve.</summary>
    public static string Resolve(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.StartsWith('@'))
        {
            return value ?? string.Empty;
        }

        var buffer = new StringBuilder(1024);
        var hr = SHLoadIndirectString(value, buffer, buffer.Capacity, IntPtr.Zero);
        return hr == 0 ? buffer.ToString() : value;
    }

    /// <summary>Expands %SystemRoot% style variables without failing on unknown ones.</summary>
    public static string Expand(string? value) =>
        value is null ? string.Empty : Environment.ExpandEnvironmentVariables(value);
}
