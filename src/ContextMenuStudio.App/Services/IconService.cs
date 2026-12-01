using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.App.Services;

/// <summary>
/// Extracts file/folder icons through the documented SHGetFileInfo API and caches
/// them per (path, index) so list virtualization stays cheap.
/// </summary>
public sealed class IconService
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000400;

    private readonly ConcurrentDictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger<IconService>? _logger;

    public IconService(ILogger<IconService>? logger = null)
    {
        _logger = logger;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint fileAttributes, ref SHFILEINFO info, uint cbSize, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    /// <summary>Returns the icon for a file, folder or icon library reference like "shell32.dll,4".</summary>
    public ImageSource? GetIcon(string? path, int index = 0)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var key = path.ToLowerInvariant() + "#" + index;
        if (_cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var expanded = Environment.ExpandEnvironmentVariables(path);
        var comma = expanded.LastIndexOf(',');
        var target = comma > 0 ? expanded[..comma].Trim() : expanded;
        var iconIndex = comma > 0 && int.TryParse(expanded[(comma + 1)..].Trim(), out var parsed) ? parsed : index;

        if (!System.IO.File.Exists(target) && !System.IO.Directory.Exists(target))
        {
            _cache[key] = null;
            return null;
        }

        try
        {
            var info = new SHFILEINFO { szDisplayName = string.Empty };
            var size = (uint)Marshal.SizeOf<SHFILEINFO>();
            var result = SHGetFileInfo(target, 0, ref info, size, SHGFI_ICON | SHGFI_LARGEICON);
            if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
            {
                _cache[key] = null;
                return null;
            }

            var source = Imaging.CreateBitmapSourceFromHIcon(
                info.hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            DestroyIcon(info.hIcon);
            _cache[key] = source;
            return source;
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Icon extraction failed for {Path}", target);
            _cache[key] = null;
            return null;
        }
    }
}
