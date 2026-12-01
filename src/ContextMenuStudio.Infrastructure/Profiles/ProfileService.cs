using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Profiles;

/// <summary>
/// Profiles capture the enabled state of entries and can switch between them.
/// Switching only touches entries the profile explicitly captured - unrelated
/// system registrations are never modified.
/// </summary>
public sealed class ProfileService : IProfileService
{
    private readonly IDatabase _database;
    private readonly IRegistryStore _registry;
    private readonly IMenuManagementService _management;
    private readonly IBackupService _backup;
    private readonly ILogger<ProfileService>? _logger;

    public ProfileService(
        IDatabase database,
        IRegistryStore registry,
        IMenuManagementService management,
        IBackupService backup,
        ILogger<ProfileService>? logger = null)
    {
        _database = database;
        _registry = registry;
        _management = management;
        _backup = backup;
        _logger = logger;
    }

    public async Task<IReadOnlyList<Profile>> GetAllAsync()
    {
        var rows = await _database.QueryAsync("SELECT json FROM profiles ORDER BY name COLLATE NOCASE");
        var profiles = new List<Profile>(rows.Count);
        foreach (var row in rows)
        {
            var profile = CmsJson.Deserialize<Profile>((string)row["json"]!);
            if (profile is not null)
            {
                profiles.Add(profile);
            }
        }

        return profiles;
    }

    public async Task<OperationResult<Profile>> CreateAsync(string name, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return OperationResult<Profile>.Fail(ResultErrorCode.ValidationError, "The profile needs a name.");
        }

        var profile = new Profile
        {
            Name = name.Trim(),
            Description = description,
            Kind = ProfileKind.Custom,
        };
        await InsertAsync(profile);
        return OperationResult<Profile>.Ok(profile);
    }

    public async Task<OperationResult<Profile>> CreateFromPresetAsync(string presetKey, string name)
    {
        var preset = ProfilePresets.Presets.FirstOrDefault(p => p.Key == presetKey);
        if (preset is null)
        {
            return OperationResult<Profile>.Fail(ResultErrorCode.ValidationError, "Unknown preset.");
        }

        var profile = new Profile
        {
            Name = name,
            Description = $"Preset: {preset.Key}",
            Kind = ProfileKind.Preset,
        };
        await InsertAsync(profile);
        return OperationResult<Profile>.Ok(profile);
    }

    public async Task<OperationResult> UpdateAsync(Profile profile)
    {
        profile.ModifiedUtc = DateTime.UtcNow;
        await InsertAsync(profile);
        return OperationResult.Ok();
    }

    public async Task<OperationResult> DeleteAsync(string profileId)
    {
        var rows = await _database.QueryAsync(
            "SELECT id FROM profiles WHERE id = @id", new Dictionary<string, object?> { ["@id"] = profileId });
        if (rows.Count == 0)
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "The profile does not exist.");
        }

        await _database.ExecuteAsync(
            "DELETE FROM profiles WHERE id = @id", new Dictionary<string, object?> { ["@id"] = profileId });
        return OperationResult.Ok();
    }

    public async Task<OperationResult<Profile>> CaptureCurrentStateAsync(
        string profileId, IReadOnlyList<MenuEntry> currentEntries)
    {
        var rows = await _database.QueryAsync(
            "SELECT json FROM profiles WHERE id = @id", new Dictionary<string, object?> { ["@id"] = profileId });
        if (rows.Count == 0)
        {
            return OperationResult<Profile>.Fail(ResultErrorCode.KeyNotFound, "The profile does not exist.");
        }

        var profile = CmsJson.Deserialize<Profile>((string)rows[0]["json"]!)!;
        profile.EntryStates = await _management.CaptureEnabledStatesAsync(currentEntries);
        profile.EntryInfos = currentEntries.ToDictionary(
            e => e.Id,
            e => new ProfileEntryInfo
            {
                DisplayName = e.DisplayName,
                Location = e.Location,
                Command = e.Command,
                KeyPath = e.KeyPath?.ToString(),
            },
            StringComparer.OrdinalIgnoreCase);

        profile.ModifiedUtc = DateTime.UtcNow;
        await InsertAsync(profile);
        _logger?.LogInformation("Profile '{Name}' captured {Count} entry states", profile.Name, profile.EntryStates.Count);
        return OperationResult<Profile>.Ok(profile);
    }

    public async Task<OperationResult> ApplyAsync(string profileId, IProgressSink progress)
    {
        var rows = await _database.QueryAsync(
            "SELECT json FROM profiles WHERE id = @id", new Dictionary<string, object?> { ["@id"] = profileId });
        if (rows.Count == 0)
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "The profile does not exist.");
        }

        var profile = CmsJson.Deserialize<Profile>((string)rows[0]["json"]!)!;
        var total = Math.Max(1, profile.EntryStates.Count);
        var done = 0;
        var changed = 0;
        var failed = new List<string>();

        await _backup.CreateBackupAsync(null, BackupReason.BeforeProfileSwitch,
            $"Before switching to profile '{profile.Name}'", progress);

        foreach (var (entryId, enabled) in profile.EntryStates)
        {
            progress.CancellationToken.ThrowIfCancellationRequested();
            progress.Report((int)(++done * 100.0 / total), $"{done}/{total}");
            if (!profile.EntryInfos.TryGetValue(entryId, out var info))
            {
                continue;
            }

            // Re-discover the live entry: keys may have changed since capture.
            var parsed = info.KeyPath is null ? null : ContextMenuStudio.Core.Models.RegistryPath.TryParse(info.KeyPath);
            if (parsed is null || !_registry.KeyExists(parsed))
            {
                continue;
            }

            var entry = new MenuEntry
            {
                Id = entryId,
                KeyPath = parsed,
                Location = info.Location,
                Kind = parsed.SubKey.Contains("shellex", StringComparison.OrdinalIgnoreCase)
                    ? MenuKind.ShellExtension
                    : MenuKind.StaticVerb,
                KeyName = LastSegment(parsed.SubKey),
                DisplayName = info.DisplayName,
                Command = info.Command,
                Enabled = !enabled,
                EffectiveHive = parsed.Hive == RegistryHiveKind.LocalMachine
                    ? RegistryHiveKind.LocalMachine
                    : RegistryHiveKind.CurrentUser,
            };

            var result = await _management.SetEnabledAsync(entry, enabled);
            if (result.Success)
            {
                changed++;
            }
            else if (result.ErrorCode is not (ResultErrorCode.ProtectedEntry or ResultErrorCode.Unsupported))
            {
                failed.Add($"{info.DisplayName}: {result.Message}");
            }
        }

        _logger?.LogInformation("Profile '{Name}' applied: {Changed} changed, {Failed} failed",
            profile.Name, changed, failed.Count);

        return failed.Count == 0
            ? OperationResult.Ok()
            : OperationResult.Fail(ResultErrorCode.OperationFailed,
                "Some entries could not be switched.", string.Join("; ", failed));
    }

    // ------------------------------------------------------------------ internals

    private async Task InsertAsync(Profile profile)
    {
        var json = CmsJson.SerializeCompact(profile);
        await _database.ExecuteAsync("""
            INSERT INTO profiles (id, name, kind, modified_utc, json)
            VALUES (@id, @name, @kind, @modified, @json)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                kind = excluded.kind,
                modified_utc = excluded.modified_utc,
                json = excluded.json
            """, new Dictionary<string, object?>
        {
            ["@id"] = profile.Id,
            ["@name"] = profile.Name,
            ["@kind"] = (int)profile.Kind,
            ["@modified"] = profile.ModifiedUtc.ToString("O"),
            ["@json"] = json,
        });
    }

    private static string LastSegment(string path)
    {
        var idx = path.LastIndexOf('\\');
        return idx < 0 ? path : path[(idx + 1)..];
    }
}
