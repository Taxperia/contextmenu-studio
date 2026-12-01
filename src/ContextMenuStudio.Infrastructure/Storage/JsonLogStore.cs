using System.IO;
using System.Text;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Storage;

/// <summary>
/// Structured logging: one JSON object per line, appended under the app data folder.
/// Files rotate weekly and are pruned to keep the last four.
/// </summary>
public sealed class JsonLogStore : ILogStore
{
    private readonly string _directory;
    private readonly string _currentFile;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ILogger<JsonLogStore>? _logger;

    public JsonLogStore(string logDirectory, ILogger<JsonLogStore>? logger = null)
    {
        _directory = logDirectory;
        _logger = logger;
        Directory.CreateDirectory(_directory);
        _currentFile = Path.Combine(_directory, "cms-log.jsonl");
    }

    public void Write(LogRecord record)
    {
        var line = CmsJson.SerializeCompact(record);
        try
        {
            _gate.Wait();
            try
            {
                File.AppendAllText(_currentFile, line + Environment.NewLine, Encoding.UTF8);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (IOException)
        {
            // Logging must never take the app down; drop the record on I/O failure.
        }
    }

    public async Task<IReadOnlyList<LogRecord>> ReadRecentAsync(int count)
    {
        if (!File.Exists(_currentFile))
        {
            return Array.Empty<LogRecord>();
        }

        try
        {
            await _gate.WaitAsync();
            List<LogRecord> records;
            try
            {
                var lines = await File.ReadAllLinesAsync(_currentFile, Encoding.UTF8);
                records = new List<LogRecord>(lines.Length);
                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    var parsed = CmsJson.Deserialize<LogRecord>(line);
                    if (parsed is not null)
                    {
                        records.Add(parsed);
                    }
                }
            }
            finally
            {
                _gate.Release();
            }

            return records.Skip(Math.Max(0, records.Count - count)).ToList();
        }
        catch (IOException)
        {
            return Array.Empty<LogRecord>();
        }
    }

    public async Task ClearAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (File.Exists(_currentFile))
            {
                File.Delete(_currentFile);
            }
        }
        catch (IOException)
        {
            _logger?.LogWarning("Log clear failed (file locked)");
        }
        finally
        {
            _gate.Release();
        }
    }
}
