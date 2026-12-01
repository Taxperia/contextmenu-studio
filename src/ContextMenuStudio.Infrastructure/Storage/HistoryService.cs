using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Storage;

/// <summary>
/// Operation history with undo/redo stored in SQLite. Every mutating service
/// records a MutationPayload so any change can be rolled back exactly.
/// </summary>
public sealed class HistoryService : IHistoryService
{
    private readonly IDatabase _database;
    private readonly MutationApplier _applier;
    private readonly ILogger<HistoryService>? _logger;

    public HistoryService(IDatabase database, MutationApplier applier, ILogger<HistoryService>? logger = null)
    {
        _database = database;
        _applier = applier;
        _logger = logger;
    }

    public bool CanUndo { get; private set; }

    public bool CanRedo { get; private set; }

    public async Task<OperationResult> RecordAsync(HistoryRecord record)
    {
        // A new operation invalidates the redo stack (classic editor semantics).
        await _database.ExecuteAsync("DELETE FROM history WHERE undone = 1");

        await _database.ExecuteAsync("""
            INSERT INTO history (id, timestamp_utc, operation, target, detail, payload, undone)
            VALUES (@id, @ts, @op, @target, @detail, @payload, 0)
            """, new Dictionary<string, object?>
        {
            ["@id"] = record.Id,
            ["@ts"] = record.TimestampUtc.ToString("O"),
            ["@op"] = record.Operation,
            ["@target"] = record.Target,
            ["@detail"] = record.Detail,
            ["@payload"] = record.UndoSnapshotJson,
        });
        _logger?.LogInformation("History: {Operation} on {Target}", record.Operation, record.Target);
        await RefreshFlagsAsync();
        return OperationResult.Ok();
    }

    public async Task<OperationResult> UndoLastAsync()
    {
        var rows = await _database.QueryAsync(
            "SELECT seq, id, operation, target, payload FROM history WHERE undone = 0 ORDER BY seq DESC LIMIT 1");
        if (rows.Count == 0)
        {
            return OperationResult.Fail(ResultErrorCode.None, "Nothing to undo.");
        }

        var row = rows[0];
        var payloadJson = row["payload"] as string;
        if (string.IsNullOrEmpty(payloadJson))
        {
            await MarkUndoneAsync((long)row["seq"]!, undone: true);
            return OperationResult.Fail(ResultErrorCode.Unsupported, "This operation cannot be undone.");
        }

        var payload = CmsJson.Deserialize<MutationPayload>(payloadJson);
        if (payload is null)
        {
            return OperationResult.Fail(ResultErrorCode.RestoreFailed, "Undo payload is corrupted.");
        }

        var apply = _applier.Apply(payload);
        if (!apply.Success)
        {
            return apply;
        }

        await MarkUndoneAsync((long)row["seq"]!, undone: true);
        _logger?.LogInformation("Undo: {Operation} on {Target}", row["operation"], row["target"]);
        await RefreshFlagsAsync();
        return OperationResult.Ok();
    }

    public async Task<OperationResult> RedoLastAsync()
    {
        var rows = await _database.QueryAsync(
            "SELECT seq, id, operation, target, payload FROM history WHERE undone = 1 ORDER BY seq ASC LIMIT 1");
        if (rows.Count == 0)
        {
            return OperationResult.Fail(ResultErrorCode.None, "Nothing to redo.");
        }

        var row = rows[0];
        var payloadJson = row["payload"] as string;
        if (string.IsNullOrEmpty(payloadJson))
        {
            return OperationResult.Fail(ResultErrorCode.Unsupported, "This operation cannot be redone.");
        }

        // Redo restores the After state; it is encoded in the same payload.
        var payload = CmsJson.Deserialize<MutationPayload>(payloadJson);
        if (payload is null)
        {
            return OperationResult.Fail(ResultErrorCode.RestoreFailed, "Redo payload is corrupted.");
        }

        var afterPayload = new MutationPayload
        {
            Before = payload.After,
            After = payload.Before,
            Files = payload.Files.Select(f => new FileMutationRecord
            {
                Path = f.Path,
                Before = f.After,
                After = f.Before,
            }).ToList(),
        };

        var apply = _applier.Apply(afterPayload);
        if (!apply.Success)
        {
            return apply;
        }

        await MarkUndoneAsync((long)row["seq"]!, undone: false);
        _logger?.LogInformation("Redo: {Operation} on {Target}", row["operation"], row["target"]);
        await RefreshFlagsAsync();
        return OperationResult.Ok();
    }

    public async Task<IReadOnlyList<HistoryRecord>> GetRecentAsync(int count)
    {
        var rows = await _database.QueryAsync(
            "SELECT id, timestamp_utc, operation, target, detail, undone FROM history ORDER BY seq DESC LIMIT @n",
            new Dictionary<string, object?> { ["@n"] = count });

        var records = new List<HistoryRecord>(rows.Count);
        foreach (var row in rows)
        {
            records.Add(new HistoryRecord
            {
                Id = (string)row["id"]!,
                TimestampUtc = DateTime.Parse((string)row["timestamp_utc"]!).ToUniversalTime(),
                Operation = (string)row["operation"]!,
                Target = row["target"] as string ?? string.Empty,
                Detail = row["detail"] as string,
                Undone = Convert.ToInt64(row["undone"]) != 0,
            });
        }

        return records;
    }

    public async Task ClearAsync()
    {
        await _database.ExecuteAsync("DELETE FROM history");
    }

    private async Task MarkUndoneAsync(long seq, bool undone)
    {
        await _database.ExecuteAsync("UPDATE history SET undone = @u WHERE seq = @seq",
            new Dictionary<string, object?> { ["@u"] = undone ? 1L : 0L, ["@seq"] = seq });
    }

    private async Task RefreshFlagsAsync()
    {
        var undoable = await _database.ScalarAsync<long?>(
            "SELECT COUNT(*) FROM history WHERE undone = 0 AND payload IS NOT NULL") ?? 0L;
        var redoable = await _database.ScalarAsync<long?>(
            "SELECT COUNT(*) FROM history WHERE undone = 1 AND payload IS NOT NULL") ?? 0L;
        CanUndo = undoable > 0;
        CanRedo = redoable > 0;
    }
}
