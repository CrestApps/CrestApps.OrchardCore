using Npgsql;
using YesSql;
using YesSql.Provider.PostgreSql;

namespace CrestApps.OrchardCore.Tests.Utilities;

/// <summary>
/// A new schema on the PostgreSQL server <see cref="ConnectionVariable"/> names, dropped when it is disposed. Tests that
/// need it are skipped without the variable, as CI's unit tests have no PostgreSQL.
/// </summary>
internal sealed class PostgreSqlTestSchema : IAsyncDisposable
{
    /// <summary>
    /// The environment variable that holds the connection string, for example of a disposable container.
    /// </summary>
    public const string ConnectionVariable = "CRESTAPPS_TEST_POSTGRES_CONNECTION";

    /// <summary>
    /// The reason a test without a server gives.
    /// </summary>
    public const string Missing = "Set " + ConnectionVariable + " to run the PostgreSQL tests.";

    private static readonly string _connectionString = Environment.GetEnvironmentVariable(ConnectionVariable);

    private readonly string _name;

    private PostgreSqlTestSchema(string name)
    {
        _name = name;
    }

    /// <summary>
    /// Gets whether a server is given.
    /// </summary>
    public static bool IsAvailable => !string.IsNullOrWhiteSpace(_connectionString);

    /// <summary>
    /// Creates the schema.
    /// </summary>
    /// <returns>The schema.</returns>
    public static async Task<PostgreSqlTestSchema> CreateAsync()
    {
        var name = $"test_{Guid.NewGuid():N}";
        await ExecuteAsync($"CREATE SCHEMA \"{name}\"");

        return new PostgreSqlTestSchema(name);
    }

    /// <summary>
    /// Points a store at the schema.
    /// </summary>
    /// <param name="configuration">The store's configuration.</param>
    public void Use(global::YesSql.IConfiguration configuration)
    {
        configuration.UsePostgreSql(_connectionString);
        configuration.Schema = _name;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
        => await ExecuteAsync($"DROP SCHEMA \"{_name}\" CASCADE");

    private static async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
