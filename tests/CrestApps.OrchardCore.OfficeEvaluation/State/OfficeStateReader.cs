using System.Data.Common;
using System.Text.Json.Nodes;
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

    private static async Task ReadDocumentsAsync(IServiceProvider services, CompanyState state)
    {
        await using var connection = services.GetRequiredService<IDbConnectionAccessor>().CreateConnection();
        await connection.OpenAsync();

        var tables = await ReadAsync(connection, DocumentTablesSql, reader => reader.GetString(0));

        if (tables.Count == 0)
        {
            throw new InvalidOperationException("The site's database has no table with documents.");
        }

        foreach (var table in tables)
        {
            foreach (var (id, type, content) in await ReadAsync(connection, $"SELECT Id, Type, Content FROM \"{table}\" ORDER BY Id", reader => (reader.GetInt64(0), GetTypeName(reader.GetString(1)), reader.GetString(2))))
            {
                // A key that the site makes for itself when something first needs it, which can be at any time.
                if (type == "KeyedHashKeyDocument")
                {
                    continue;
                }

                var facts = JsonNode.Parse(content) as JsonObject ?? new JsonObject { ["Value"] = content };

                // The templates that come with a module get new ids whenever the site starts.
                if (type == "AIProfileTemplate")
                {
                    facts.Remove("ItemId");
                }

                if (type == "ContentItem")
                {
                    AddContentItem(state, facts);
                }
                else
                {
                    state.Add($"{StateCoverage.DocumentsPrefix}{type}", $"{table}:{id}", facts);
                }
            }
        }
    }

    // Every change of a content item is a new document, so the item is read as its latest version is.
    private static void AddContentItem(CompanyState state, JsonObject facts)
    {
        if (facts["Latest"]?.GetValue<bool>() == true)
        {
            state.Add($"{StateCoverage.DocumentsPrefix}ContentItem/{facts["ContentType"]?.GetValue<string>()}", facts["ContentItemId"].GetValue<string>(), facts);
        }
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

    // "CrestApps.OrchardCore.Orders.Core.Models.Order, CrestApps.OrchardCore.Orders.Core" is an Order.
    private static string GetTypeName(string type)
    {
        var name = type.Split(',')[0];

        return name.Substring(name.LastIndexOfAny(['.', '+']) + 1);
    }
}
