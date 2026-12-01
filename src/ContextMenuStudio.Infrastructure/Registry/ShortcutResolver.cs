using System.Runtime.InteropServices;
using System.IO;

namespace ContextMenuStudio.Infrastructure.Registry;

/// <summary>
/// Resolves .lnk shortcut targets through the documented WScript.Shell COM automation object,
/// which wraps IShellLink and stays available on Windows 10 and 11 without interop assemblies.
/// </summary>
public static class ShortcutResolver
{
    public static string? ResolveTarget(string lnkPath) =>
        // WScript.Shell COM automation must run on an STA thread; scanner calls arrive
        // from thread pool (MTA) contexts, so marshal when needed.
        RunSta(() => ResolveTargetCore(lnkPath));

    private static T RunSta<T>(Func<T> func)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            return func();
        }

        T? result = default;
        var thread = new Thread(() => result = func())
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        // Never let a misbehaving COM call stall the scan; skip after a short timeout.
        if (!thread.Join(TimeSpan.FromSeconds(2)))
        {
            return default!;
        }

        return result!;
    }

    private static string? ResolveTargetCore(string lnkPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell", throwOnError: false);
            if (shellType is null)
            {
                return null;
            }

            var shell = Activator.CreateInstance(shellType);
            if (shell is null)
            {
                return null;
            }

            try
            {
                dynamic shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    System.Reflection.BindingFlags.InvokeMethod,
                    null, shell, new object[] { lnkPath })!;
                var target = (string?)shortcut.TargetPath;
                var args = (string?)shortcut.Arguments;
                if (string.IsNullOrWhiteSpace(target))
                {
                    return null;
                }

                return string.IsNullOrWhiteSpace(args) ? target : $"{target} {args}";
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }
        catch (COMException)
        {
            return null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }
}
