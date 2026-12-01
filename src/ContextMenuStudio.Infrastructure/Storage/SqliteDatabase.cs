using Microsoft.Data.Sqlite;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Storage;

/// <summary>
/// Single SQLite database for application data: settings, custom items, profiles,
/// backup index, template installs and history. Schema is created idempotently.
/// </summary>
public sealed class SqliteDatabase : IDatabase, IDisposable
{
    private const int SchemaVersion = 1;

    private readonly string _connectionString;
    private readonly ILogger<SqliteDatabase>? _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SqliteConnection? _connection;

    public SqliteDatabase(string databasePath, ILogger<SqliteDatabase>? logger = null)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString();
        _logger = logger;
    }

    public async Task InitializeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await EnsureOpenAsync();
            await _connection.OpenAsync();

            const string schema = """
                CREATE TABLE IF NOT EXISTS app_meta (
                    key TEXT PRIMARY KEY,
                    value TEXT
                );
                CREATE TABLE IF NOT EXISTS settings (
                    id INTEGER PRIMARY KEY CHECK (id = 1),
                    json TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS custom_items (
                    id TEXT PRIMARY KEY,
                    verb_name TEXT NOT NULL,
                    title TEXT NOT NULL,
                    enabled INTEGER NOT NULL DEFAULT 1,
                    modified_utc TEXT NOT NULL,
                    json TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS profiles (
                    id TEXT PRIMARY KEY,
                    name TEXT NOT NULL,
                    kind INTEGER NOT NULL,
                    modified_utc TEXT NOT NULL,
                    json TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS backups (
                    id TEXT PRIMARY KEY,
                    created_utc TEXT NOT NULL,
                    reason INTEGER NOT NULL,
                    description TEXT,
                    key_count INTEGER NOT NULL DEFAULT 0,
                    file_count INTEGER NOT NULL DEFAULT 0,
                    size_bytes INTEGER NOT NULL DEFAULT 0,
                    file_name TEXT NOT NULL,
                    checksum TEXT
                );
                CREATE TABLE IF NOT EXISTS template_installs (
                    template_key TEXT PRIMARY KEY,
                    custom_item_id TEXT,
                    installed_utc TEXT NOT NULL,
                    json TEXT
                );
                CREATE TABLE IF NOT EXISTS history (
                    seq INTEGER PRIMARY KEY AUTOINCREMENT,
                    id TEXT NOT NULL UNIQUE,
                    timestamp_utc TEXT NOT NULL,
                    operation TEXT NOT NULL,
                    target TEXT,
                    detail TEXT,
                    payload TEXT,
                    undone INTEGER NOT NULL DEFAULT 0
                );
                CREATE INDEX IF NOT EXISTS idx_history_seq ON history (seq DESC);
                """;

            // Uses the un-gated core (the gate is already held here; SemaphoreSlim is not reentrant).
            await ExecuteCoreNoGateAsync(schema, null);

            var current = await ScalarNoGateAsync<long?>("SELECT value FROM app_meta WHERE key = 'schema_version'", null);
            if (current is null)
            {
                await ExecuteCoreNoGateAsync(
                    "INSERT INTO app_meta (key, value) VALUES ('schema_version', @v)",
                    new Dictionary<string, object?> { ["@v"] = SchemaVersion.ToString() });
            }

            _logger?.LogInformation("Database initialized (schema {Version})", SchemaVersion);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<int> ExecuteAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null)
        => ExecuteCoreAsync(sql, parameters);

    public async Task<List<Dictionary<string, object?>>> QueryAsync(
        string sql, IReadOnlyDictionary<string, object?>? parameters = null)
    {
        await _gate.WaitAsync();
        try
        {
            return await QueryCoreNoGateAsync(sql, parameters);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<T?> ScalarAsync<T>(string sql, IReadOnlyDictionary<string, object?>? parameters = null)
    {
        await _gate.WaitAsync();
        try
        {
            return await ScalarNoGateAsync<T>(sql, parameters);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<int> ExecuteCoreAsync(string sql, IReadOnlyDictionary<string, object?>? parameters)
    {
        await _gate.WaitAsync();
        try
        {
            return await ExecuteCoreNoGateAsync(sql, parameters);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Caller must already hold the gate (used by InitializeAsync to avoid re-entrant waits).</summary>
    private async Task<int> ExecuteCoreNoGateAsync(string sql, IReadOnlyDictionary<string, object?>? parameters)
    {
        await EnsureOpenAsync();
        using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        Bind(cmd, parameters);
        return await cmd.ExecuteNonQueryAsync();
    }

    private async Task<List<Dictionary<string, object?>>> QueryCoreNoGateAsync(
        string sql, IReadOnlyDictionary<string, object?>? parameters)
    {
        await EnsureOpenAsync();
        using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        Bind(cmd, parameters);

        var rows = new List<Dictionary<string, object?>>();
        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = new Dictionary<string, object?>(reader.FieldCount, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return rows;
    }

    private async Task<T?> ScalarNoGateAsync<T>(string sql, IReadOnlyDictionary<string, object?>? parameters)
    {
        await EnsureOpenAsync();
        using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        Bind(cmd, parameters);
        var raw = await cmd.ExecuteScalarAsync();
        if (raw is null or DBNull)
        {
            return default;
        }

        var targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return (T)Convert.ChangeType(raw, targetType);
    }

    private async Task EnsureOpenAsync()
    {
        _connection ??= new SqliteConnection(_connectionString);
        if (_connection.State != System.Data.ConnectionState.Open)
        {
            await _connection.OpenAsync();
        }
    }

    private static void Bind(SqliteCommand cmd, IReadOnlyDictionary<string, object?>? parameters)
    {
        if (parameters is null)
        {
            return;
        }

        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _connection = null;
        _gate.Dispose();
    }
}
