using System.Data.Common;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// One database made on a database server for one run of a test host, and dropped with it. A run that was killed leaves its
/// database behind; the next run on that server drops those more than a day old.
/// </summary>
internal sealed class TestServerDatabase : IAsyncDisposable
{
    private const string NamePrefix = "crestapps_tests_";

    private const string DateFormat = "yyyyMMdd";

    private readonly TestDatabaseKind _kind;
    private readonly string _name;

    private TestServerDatabase(TestDatabaseKind kind, string name)
    {
        _kind = kind;
        _name = name;
    }

    /// <summary>
    /// Gets the connection string of the database.
    /// </summary>
    public string ConnectionString => ConnectionStringOf(_name);

    /// <summary>
    /// Creates a database on a server.
    /// </summary>
    /// <param name="kind">The server: PostgreSQL or SQL Server.</param>
    /// <returns>The database.</returns>
    public static async Task<TestServerDatabase> CreateAsync(TestDatabaseKind kind)
    {
        var today = DateTime.UtcNow.Date;
        var database = new TestServerDatabase(kind, NameFor(today));

        await database.DropLeftoversAsync(today);
        await database.ExecuteOnServerAsync($"CREATE DATABASE {database.Quote(database._name)}");

        return database;
    }

    /// <summary>
    /// Returns a new database name that says the day it was made.
    /// </summary>
    /// <param name="today">The day.</param>
    /// <returns>The name.</returns>
    internal static string NameFor(DateTime today)
        => $"{NamePrefix}{today.ToString(DateFormat, CultureInfo.InvariantCulture)}_{Guid.NewGuid():N}";

    /// <summary>
    /// Returns whether a database was left behind by a run that was killed more than a day ago.
    /// </summary>
    /// <param name="name">The database's name.</param>
    /// <param name="today">Today.</param>
    /// <returns><see langword="true"/> when it can be dropped.</returns>
    internal static bool IsLeftover(string name, DateTime today)
        => name.StartsWith(NamePrefix, StringComparison.Ordinal)
            && name.Length > NamePrefix.Length + DateFormat.Length
            && DateTime.TryParseExact(name.AsSpan(NamePrefix.Length, DateFormat.Length), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            && day < today.AddDays(-1);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await DropAsync(_name);
        }
        catch (DbException)
        {
            // Disposing runs after a failure too; it must not hide that failure. A later run drops the database.
        }
    }

    private async Task DropLeftoversAsync(DateTime today)
    {
        foreach (var name in await ReadNamesAsync())
        {
            if (!IsLeftover(name, today))
            {
                continue;
            }

            try
            {
                await DropAsync(name);
            }
            catch (DbException)
            {
                // Another run drops it at the same time.
            }
        }
    }

    private async Task DropAsync(string name)
    {
        if (_kind == TestDatabaseKind.PostgreSql)
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {Quote(name)} WITH (FORCE)");

            return;
        }

        SqlConnection.ClearAllPools();
        await ExecuteOnServerAsync($"ALTER DATABASE {Quote(name)} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {Quote(name)};");
    }

    private async Task<List<string>> ReadNamesAsync()
    {
        await using var connection = await OpenServerAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = _kind == TestDatabaseKind.PostgreSql ? "SELECT datname FROM pg_database" : "SELECT name FROM sys.databases";

        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = await OpenServerAsync();
        await using var command = connection.CreateCommand();

        // The names are made here, or are read from the server and match that form; never from input.
#pragma warning disable CA2100
        command.CommandText = sql;
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }

    private async Task<DbConnection> OpenServerAsync()
    {
        var connectionString = ConnectionStringOf(_kind == TestDatabaseKind.PostgreSql ? "postgres" : "master");
        DbConnection connection = _kind == TestDatabaseKind.PostgreSql ? new NpgsqlConnection(connectionString) : new SqlConnection(connectionString);

        await connection.OpenAsync();

        return connection;
    }

    private string ConnectionStringOf(string database) => _kind == TestDatabaseKind.PostgreSql
        ? new NpgsqlConnectionStringBuilder(TestDatabase.PostgreSqlConnectionString) { Database = database }.ConnectionString
        : new SqlConnectionStringBuilder(TestDatabase.SqlServerConnectionString) { InitialCatalog = database }.ConnectionString;

    private string Quote(string name) => _kind == TestDatabaseKind.PostgreSql ? $"\"{name}\"" : $"[{name}]";
}
