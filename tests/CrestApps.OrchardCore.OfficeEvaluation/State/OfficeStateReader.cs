using System.Data.Common;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;

namespace CrestApps.OrchardCore.OfficeEvaluation.State;

/// <summary>
/// Reads everything a run can have changed: the business state of the company, every document the site stores, and what it
/// sent.
/// </summary>
public static class OfficeStateReader
{
    private const string WritesTable = "OfficeEvaluationWrites";

    // A content type or an index can have a table whose name ends the same way, so the columns are looked at too.
    private const string DocumentTablesSql = """
        SELECT found.name
        FROM sqlite_master AS found
        WHERE found.type = 'table'
            AND found.name LIKE '%Document'
            AND (SELECT COUNT(*) FROM pragma_table_info(found.name) AS field WHERE field.name IN ('Id', 'Type', 'Content', 'Version')) = 4
        ORDER BY found.name
        """;

    /// <summary>
    /// Reads the state.
    /// </summary>
    /// <param name="host">The host, with an outbound recorder.</param>
    /// <param name="tenantName">The tenant.</param>
    /// <param name="layers">The layers of the company that were set up. Empty means every layer.</param>
    /// <returns>The state.</returns>
    public static async Task<CompanyState> ReadAsync(OrchardTestHost host, string tenantName, IReadOnlyList<string> layers)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrEmpty(tenantName);

        var state = await ReferenceCompany.ReferenceCompany.ReadStateAsync(host, tenantName, [.. layers ?? []]);

        await host.InTenantAsync(tenantName, services => ReadDocumentsAsync(services, state));
        ReadMessages(host.Outbound, state);

        return state;
    }

    /// <summary>
    /// Makes the site keep a copy of every document it stores or deletes from now on, in the database it stores it in. What
    /// is rolled back is not kept.
    /// </summary>
    /// <param name="services">The services of the tenant.</param>
    /// <returns>A task.</returns>
    internal static async Task KeepWritesAsync(IServiceProvider services)
    {
        await using var connection = await OpenAsync(services);

        await ExecuteAsync(connection, $"CREATE TABLE {WritesTable} (Number INTEGER PRIMARY KEY AUTOINCREMENT, Source TEXT, Id INTEGER, Type TEXT, Content TEXT, IsDeleted INTEGER)");

        foreach (var table in await ReadTablesAsync(connection))
        {
            foreach (var (operation, row) in new[] { ("INSERT", "NEW"), ("UPDATE", "NEW"), ("DELETE", "OLD") })
            {
                await ExecuteAsync(connection, $"""
                    CREATE TRIGGER "{WritesTable}_{table}_{operation}" AFTER {operation} ON "{table}"
                    BEGIN
                        INSERT INTO {WritesTable} (Source, Id, Type, Content, IsDeleted) VALUES ('{table}', {row}.Id, {row}.Type, {row}.Content, {(operation == "DELETE" ? 1 : 0)});
                    END
                    """);
            }
        }
    }

    /// <summary>
    /// Reads every document the site stored or deleted since the run started, in order, also what was changed again later.
    /// </summary>
    /// <param name="services">The services of the tenant.</param>
    /// <returns>The documents, each as it was then.</returns>
    internal static async Task<IReadOnlyList<StoredDocument>> ReadWritesAsync(IServiceProvider services)
    {
        await using var connection = await OpenAsync(services);

        var writes = await ReadAsync(connection, $"SELECT Source, Id, Type, Content, IsDeleted FROM {WritesTable} ORDER BY Number", reader => StoredDocument.Read(reader.GetString(0), reader.GetInt64(1), reader.GetString(2), reader.GetString(3), reader.GetBoolean(4)));

        return [.. writes.Where(document => document is not null)];
    }

    private static async Task ReadDocumentsAsync(IServiceProvider services, CompanyState state)
    {
        await using var connection = await OpenAsync(services);

        foreach (var table in await ReadTablesAsync(connection))
        {
            foreach (var document in await ReadAsync(connection, $"SELECT Id, Type, Content FROM \"{table}\" ORDER BY Id", reader => StoredDocument.Read(table, reader.GetInt64(0), reader.GetString(1), reader.GetString(2))))
            {
                if (document is not null)
                {
                    state.Add(document.Area, document.Id, document.Facts);
                }
            }
        }
    }

    private static async Task<DbConnection> OpenAsync(IServiceProvider services)
    {
        var connection = services.GetRequiredService<IDbConnectionAccessor>().CreateConnection();
        await connection.OpenAsync();

        return connection;
    }

    private static async Task<List<string>> ReadTablesAsync(DbConnection connection)
    {
        var tables = await ReadAsync(connection, DocumentTablesSql, reader => reader.GetString(0));

        return tables.Count > 0 ? tables : throw new InvalidOperationException("The site's database has no table with documents.");
    }

    private static async Task ExecuteAsync(DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static void ReadMessages(OutboundRecorder outbound, CompanyState state)
    {
        if (outbound is null)
        {
            return;
        }

        Add("emails", outbound.Emails);
        Add("texts", outbound.Texts);
        Add("notifications", outbound.Notifications);
        Add("requests", outbound.Requests);

        void Add<T>(string area, IReadOnlyList<T> messages)
        {
            state.AddArea(area);

            for (var number = 0; number < messages.Count; number++)
            {
                state.Add(area, $"{number + 1:0000}", messages[number]);
            }
        }
    }

    private static async Task<List<T>> ReadAsync<T>(DbConnection connection, string sql, Func<DbDataReader, T> read)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;

        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<T>();

        while (await reader.ReadAsync())
        {
            rows.Add(read(reader));
        }

        return rows;
    }
}
