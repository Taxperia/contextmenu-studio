using System.Runtime.InteropServices;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Shell;

/// <summary>
/// Notifies the shell that registrations changed via the documented
/// SHChangeNotify(SHCNE_ASSOCCHANGED) call, and can restart Explorer on request.
/// </summary>
public sealed class ExplorerRefreshService : IExplorerRefreshService
{
    private const uint SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_IDLIST = 0x0000;

    private readonly ILogger<ExplorerRefreshService>? _logger;

    public ExplorerRefreshService(ILogger<ExplorerRefreshService>? logger = null)
    {
        _logger = logger;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    public void NotifyMenusChanged()
    {
        try
        {
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger?.LogDebug("Shell notified: association changed");
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "SHChangeNotify failed");
        }
    }

    public Task<OperationResult> RestartExplorerAsync()
    {
        try
        {
            var processes = System.Diagnostics.Process.GetProcessesByName("explorer");
            foreach (var process in processes)
            {
                process.Kill(entireProcessTree: false);
                process.Dispose();
            }

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                UseShellExecute = true,
            });

            _logger?.LogInformation("Explorer restarted by user request");
            return Task.FromResult(OperationResult.Ok());
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Explorer restart failed");
            return Task.FromResult(OperationResult.Fail(
                ResultErrorCode.OperationFailed, "Explorer could not be restarted.", ex.Message));
        }
    }
}
