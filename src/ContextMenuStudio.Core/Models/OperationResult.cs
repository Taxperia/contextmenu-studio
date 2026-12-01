namespace ContextMenuStudio.Core.Models;

/// <summary>Standard result envelope for service operations. Never throws for expected failures.</summary>
public class OperationResult
{
    public bool Success { get; init; }
    public ResultErrorCode ErrorCode { get; init; } = ResultErrorCode.None;
    public string? Message { get; init; }
    public string? Detail { get; init; }

    public static OperationResult Ok(string? message = null) => new() { Success = true, Message = message };
    public static OperationResult Fail(ResultErrorCode code, string message, string? detail = null) =>
        new() { Success = false, ErrorCode = code, Message = message, Detail = detail };
}

public sealed class OperationResult<T> : OperationResult
{
    public T? Value { get; init; }

    public static OperationResult<T> Ok(T value, string? message = null) =>
        new() { Success = true, Value = value, Message = message };

    public new static OperationResult<T> Fail(ResultErrorCode code, string message, string? detail = null) =>
        new() { Success = false, ErrorCode = code, Message = message, Detail = detail };

    public static OperationResult<T> FromFailure(OperationResult result) =>
        new() { Success = false, ErrorCode = result.ErrorCode, Message = result.Message, Detail = result.Detail };
}

/// <summary>A single change recorded by the history/undo service.</summary>
public sealed class HistoryRecord
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
    public string Operation { get; init; } = string.Empty;
    public string Target { get; init; } = string.Empty;
    public string? Detail { get; init; }
    public string? UndoSnapshotJson { get; init; }
    public string? RedoSnapshotJson { get; init; }
    public bool Undone { get; set; }
}

/// <summary>Structured log record persisted as JSON lines.</summary>
public sealed class LogRecord
{
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
    public LogEntryKind Kind { get; init; } = LogEntryKind.Info;
    public string Category { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string? Detail { get; init; }
    public string? ExceptionType { get; init; }
    public string? ExceptionMessage { get; init; }
}
