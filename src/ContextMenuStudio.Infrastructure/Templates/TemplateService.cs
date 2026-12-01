using System.IO;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Custom;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Templates;

/// <summary>Installs templates as real custom items, tracking dependency availability.</summary>
public sealed class TemplateService : ITemplateService
{
    private readonly IDatabase _database;
    private readonly ICustomMenuService _customMenus;
    private readonly ILogger<TemplateService>? _logger;
    private IReadOnlyList<TemplateDefinition>? _catalog;

    public TemplateService(IDatabase database, ICustomMenuService customMenus, ILogger<TemplateService>? logger = null)
    {
        _database = database;
        _customMenus = customMenus;
        _logger = logger;
    }

    public async Task<IReadOnlyList<TemplateDefinition>> GetTemplatesAsync()
    {
        _catalog ??= TemplateCatalog.CreateAll();

        // Mark previously installed templates from the database.
        var rows = await _database.QueryAsync("SELECT template_key FROM template_installs");
        var installed = rows.Select(r => (string)r["template_key"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var template in _catalog)
        {
            template.IsInstalled = installed.Contains(template.Key);
        }

        return _catalog;
    }

    public async Task<ExternalDependency[]> CheckDependenciesAsync(TemplateDefinition template)
    {
        await Task.Yield();
        var result = new ExternalDependency[template.Dependencies.Count];
        for (var i = 0; i < template.Dependencies.Count; i++)
        {
            var dep = template.Dependencies[i];
            var copy = new ExternalDependency
            {
                Name = dep.Name,
                CheckKind = dep.CheckKind,
                Target = dep.Target,
            };
            copy.ResolvedPath = dep.CheckKind switch
            {
                DependencyCheckKind.BundledWithWindows => FindInWindows(dep.Target),
                DependencyCheckKind.PathSearch => CustomMenuService.FindOnPath(dep.Target) ?? FindWellKnown(dep.Target),
                DependencyCheckKind.WellKnownPath => FindWellKnown(dep.Target),
                _ => null,
            };
            result[i] = copy;
        }

        return result;
    }

    public async Task<OperationResult> InstallAsync(TemplateDefinition template, IReadOnlyList<MenuLocation> locations, string? iconPath = null)
    {
        var missing = (await CheckDependenciesAsync(template)).Where(d => !d.IsAvailable).ToList();
        if (missing.Any(d => d.CheckKind == DependencyCheckKind.PathSearch))
        {
            return OperationResult.Fail(ResultErrorCode.ValidationError,
                $"Required dependencies are missing: {string.Join(", ", missing.Select(m => m.Name))}",
                "The template needs this software installed and on PATH.");
        }

        var item = await BuildCustomItemAsync(template, locations, iconPath);
        item.Title = LocalizationFallbackTitle(template);
        var save = await _customMenus.SaveAsync(item, applyToRegistry: true);
        if (!save.Success)
        {
            return save;
        }

        await _database.ExecuteAsync("""
            INSERT INTO template_installs (template_key, custom_item_id, installed_utc, json)
            VALUES (@key, @itemId, @utc, @json)
            ON CONFLICT(template_key) DO UPDATE SET
                custom_item_id = excluded.custom_item_id,
                installed_utc = excluded.installed_utc,
                json = excluded.json
            """, new Dictionary<string, object?>
        {
            ["@key"] = template.Key,
            ["@itemId"] = save.Value!.Id,
            ["@utc"] = DateTime.UtcNow.ToString("O"),
            ["@json"] = CmsJson.SerializeCompact(save.Value),
        });

        template.IsInstalled = true;
        _logger?.LogInformation("Template {Key} installed", template.Key);
        return OperationResult.Ok();
    }

    public async Task<OperationResult> UninstallAsync(TemplateDefinition template)
    {
        var rows = await _database.QueryAsync(
            "SELECT custom_item_id FROM template_installs WHERE template_key = @key",
            new Dictionary<string, object?> { ["@key"] = template.Key });
        if (rows.Count == 0)
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "The template is not installed.");
        }

        var itemId = (string)rows[0]["custom_item_id"]!;
        var delete = await _customMenus.DeleteAsync(itemId, removeFromRegistry: true);
        if (!delete.Success && delete.ErrorCode != ResultErrorCode.KeyNotFound)
        {
            return delete;
        }

        await _database.ExecuteAsync(
            "DELETE FROM template_installs WHERE template_key = @key",
            new Dictionary<string, object?> { ["@key"] = template.Key });

        template.IsInstalled = false;
        _logger?.LogInformation("Template {Key} uninstalled", template.Key);
        return OperationResult.Ok();
    }

    public Task<CustomMenuItem> BuildCustomItemAsync(
        TemplateDefinition template, IReadOnlyList<MenuLocation> locations, string? iconPath) =>
        Task.FromResult(TemplateItemFactory.Build(template, locations, iconPath));

    // ------------------------------------------------------------------ internals

    /// <summary>Uses the template key's readable form until localization applies the proper display name.</summary>
    private static string LocalizationFallbackTitle(TemplateDefinition template) =>
        template.NameResourceKey.Replace("Template.", string.Empty)
            .Replace("Open", "Open").Trim();

    private static string? FindInWindows(string fileName)
    {
        var system32 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", fileName);
        return File.Exists(system32) ? system32 : null;
    }

    private static string? FindWellKnown(string target)
    {
        var expanded = Environment.ExpandEnvironmentVariables(target);
        if (File.Exists(expanded))
        {
            return expanded;
        }

        // git-bash.exe lives in the Git root while git.exe is in bin/; try sibling folders.
        var directory = Path.GetDirectoryName(expanded);
        if (directory is not null && Directory.Exists(directory))
        {
            var candidate = Path.Combine(directory, Path.GetFileName(expanded));
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
