using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Runtime.CompilerServices;
using MySqlConnector;
using Npgsql;

namespace CrestApps.OrchardCore.MoodleExporter.Database;

/// <summary>
/// Reads the database of a Moodle. Everything is read in one read-only transaction that sees the database as it was when
/// it began, so the numbers of two tables belong together while people keep working.
/// </summary>
internal sealed class MoodleDatabase : IAsyncDisposable
{
    private readonly DbConnection _connection;
    private readonly DatabaseSettings _settings;
    private readonly char _quote;
    private DbTransaction _snapshot;
    private Dictionary<string, HashSet<string>> _columns;

    private MoodleDatabase(DbConnection connection, DatabaseSettings settings)
    {
        _connection = connection;
        _settings = settings;
        _quote = settings.IsPostgreSql ? '"' : '`';
    }

    /// <summary>
    /// Opens the database and begins the transaction.
    /// </summary>
    /// <param name="settings">How to reach it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The database.</returns>
    public static async Task<MoodleDatabase> OpenAsync(DatabaseSettings settings, CancellationToken cancellationToken)
    {
        var database = new MoodleDatabase(settings.IsPostgreSql ? ForPostgreSql(settings) : ForMySql(settings), settings);

        try
        {
            await database._connection.OpenAsync(cancellationToken);
            await database.BeginAsync(cancellationToken);

            return database;
        }
        catch (Exception exception) when (exception is DbException or TimeoutException or System.Net.Sockets.SocketException)
        {
            await database.DisposeAsync();

            throw new ExporterException($"The database '{settings.Name}' on '{settings.Socket ?? settings.Host}' can't be opened: {exception.Message}");
        }
        catch
        {
            await database.DisposeAsync();

            throw;
        }
    }

    /// <summary>
    /// Gets whether the database has a table.
    /// </summary>
    /// <param name="table">The table, without the prefix.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool HasTable(string table)
        => _columns.ContainsKey(_settings.Prefix + table);

    /// <summary>
    /// Gets the columns of a table.
    /// </summary>
    /// <param name="table">The table, without the prefix.</param>
    /// <returns>The columns. They are empty for a table that isn't there.</returns>
    public IReadOnlySet<string> GetColumns(string table)
        => _columns.TryGetValue(_settings.Prefix + table, out var columns) ? columns : new HashSet<string>();

    /// <summary>
    /// Puts a name between quotes, as names such as <c>groups</c> mean something in SQL.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The quoted name.</returns>
    public string Quote(string name)
        => name.Contains(_quote) ? throw new ExporterException($"The name {name} can't be used.") : $"{_quote}{name}{_quote}";

    /// <summary>
    /// Reads rows one after the other, without holding them.
    /// </summary>
    /// <param name="sql">The query, in which <c>{name}</c> is a table without its prefix.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A reader that stands on each row in turn.</returns>
    public async IAsyncEnumerable<DbDataReader> ReadAsync(string sql, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(Resolve(sql));
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            yield return reader;
        }
    }

    /// <summary>
    /// Reads a number, such as a count.
    /// </summary>
    /// <param name="sql">The query, in which <c>{name}</c> is a table without its prefix.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The number, or 0 when there is none.</returns>
    public async Task<long> ReadNumberAsync(string sql, CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(Resolve(sql));
        var value = await command.ExecuteScalarAsync(cancellationToken);

        return value is null or DBNull ? 0 : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Gets a value as the text Moodle's own backups have.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="ordinal">The place of the column.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public static string GetText(DbDataReader reader, int ordinal)
        => reader.GetValue(ordinal) switch
        {
            null or DBNull => null,
            string text => text,
            bool flag => flag ? "1" : "0",
            IFormattable value => value.ToString(null, CultureInfo.InvariantCulture),
            var value => value.ToString(),
        };

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_snapshot is not null)
        {
            await _snapshot.DisposeAsync();
        }

        await _connection.DisposeAsync();
    }

    private async Task BeginAsync(CancellationToken cancellationToken)
    {
        if (_connection is MySqlConnection mySql)
        {
            _snapshot = await mySql.BeginTransactionAsync(IsolationLevel.Snapshot, isReadOnly: true, cancellationToken);
        }
        else
        {
            _snapshot = await _connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await using var readOnly = CreateCommand("SET TRANSACTION READ ONLY");
            await readOnly.ExecuteNonQueryAsync(cancellationToken);
        }

        _columns = new(StringComparer.Ordinal);
        await using var command = CreateCommand(_settings.IsPostgreSql
            ? "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = ANY (current_schemas(false))"
            : "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = DATABASE()");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            if (!_columns.TryGetValue(reader.GetString(0), out var columns))
            {
                _columns[reader.GetString(0)] = columns = new HashSet<string>(StringComparer.Ordinal);
            }

            columns.Add(reader.GetString(1));
        }
    }

    private DbCommand CreateCommand(string sql)
    {
        var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = _snapshot;

        // Counting a large table takes as long as it takes.
        command.CommandTimeout = 0;

        return command;
    }

    private string Resolve(string sql)
    {
        var parts = sql.Split('{', '}');

        // Every second part stood between braces.
        for (var index = 1; index < parts.Length; index += 2)
        {
            parts[index] = Quote(_settings.Prefix + parts[index]);
        }

        return string.Concat(parts);
    }

    private static MySqlConnection ForMySql(DatabaseSettings settings)
        => new(new MySqlConnectionStringBuilder
        {
            Server = settings.Socket ?? settings.Host,
            ConnectionProtocol = settings.Socket is null ? MySqlConnectionProtocol.Sockets : MySqlConnectionProtocol.UnixSocket,
            Port = settings.Port == 0 ? 3306 : settings.Port,
            Database = settings.Name,
            UserID = settings.User,
            Password = settings.Password,
            SslMode = MySqlSslMode.Preferred,
            TreatTinyAsBoolean = false,
            Pooling = false,
        }.ConnectionString);

    private static NpgsqlConnection ForPostgreSql(DatabaseSettings settings)
        => new(new NpgsqlConnectionStringBuilder
        {
            Host = settings.Socket ?? settings.Host,
            Port = settings.Port == 0 ? 5432 : (int)settings.Port,
            Database = settings.Name,
            Username = settings.User,
            Password = settings.Password,
            SslMode = SslMode.Prefer,
            Pooling = false,
        }.ConnectionString);
}
