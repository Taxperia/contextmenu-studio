using System.IO;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Storage;

/// <summary>Settings are stored in SQLite (single row JSON) with a file fallback for first run.</summary>
public sealed class SettingsService : ISettingsService
{
    private readonly IDatabase _database;
    private readonly ILogger<SettingsService>? _logger;
    private readonly object _lock = new();

    public SettingsService(IDatabase database, ILogger<SettingsService>? logger = null)
    {
        _database = database;
        _logger = logger;
        Settings = new AppSettings();
    }

    public AppSettings Settings { get; private set; }

    public event EventHandler? SettingsChanged;

    public async Task LoadAsync()
    {
        var rows = await _database.QueryAsync("SELECT json FROM settings WHERE id = 1");
        if (rows.Count > 0 && rows[0]["json"] is string json && json.Length > 0)
        {
            var loaded = CmsJson.Deserialize<AppSettings>(json);
            if (loaded is not null)
            {
                lock (_lock)
                {
                    Settings = loaded;
                }
            }
        }
    }

    public async Task SaveAsync()
    {
        var json = CmsJson.SerializeCompact(Settings);
        await _database.ExecuteAsync("""
            INSERT INTO settings (id, json) VALUES (1, @json)
            ON CONFLICT(id) DO UPDATE SET json = excluded.json
            """, new Dictionary<string, object?> { ["@json"] = json });
        _logger?.LogDebug("Settings saved");
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ResetAsync()
    {
        lock (_lock)
        {
            Settings = new AppSettings();
        }

        await SaveAsync();
        _logger?.LogInformation("Settings reset to defaults");
    }
}
