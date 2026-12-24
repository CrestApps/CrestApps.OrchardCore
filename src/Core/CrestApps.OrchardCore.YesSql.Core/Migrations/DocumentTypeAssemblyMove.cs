using System.Data.Common;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.YesSql.Core.Migrations;

/// <summary>
/// Points stored documents at the assembly their type moved to, so they are still found after a type moves from a
/// module into its <c>.Abstractions</c> or <c>.Core</c> project.
/// </summary>
/// <remarks>
/// The data layer stores the type of each document as <c>Namespace.TypeName, AssemblyName</c>. A query on a document
/// type without an index matches that name exactly, and a document read without a type is resolved from it. A type that
/// keeps its namespace but moves to another assembly is therefore a different type to the data layer: such a query no
/// longer finds the documents saved before the move, and their stored type no longer resolves. This step
/// rewrites the stored name of each moved type, matching it exactly, on the migration's own connection and transaction
/// (a second connection would wait on the migration's write lock on SQLite). It only matches the one-document-per-record
/// shape; a type kept inside one <c>DictionaryDocument&lt;T&gt;</c> carries a longer name and needs its own rewrite.
/// Documents already rewritten no longer match, so the step can run again.
/// </remarks>
public static class DocumentTypeAssemblyMove
{
    private const string TypeColumnName = "Type";

    /// <summary>
    /// Rewrites the stored type of every document of the given types from the assembly they were in to the assembly
    /// they are in now.
    /// </summary>
    /// <param name="schemaBuilder">The active schema builder.</param>
    /// <param name="store">The YesSql store.</param>
    /// <param name="collection">The collection whose document table holds the documents; empty for the default one.</param>
    /// <param name="legacyAssemblyName">The name of the assembly the types were in.</param>
    /// <param name="types">The types that moved; each one's current assembly is where it is now.</param>
    /// <returns>The number of documents rewritten.</returns>
    public static async Task<int> MoveAsync(ISchemaBuilder schemaBuilder, IStore store, string collection, string legacyAssemblyName, params Type[] types)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrEmpty(legacyAssemblyName);
        ArgumentNullException.ThrowIfNull(types);

        var tableName = schemaBuilder.TablePrefix + schemaBuilder.TableNameConvention.GetDocumentTable(collection ?? string.Empty);
        var quotedTableName = schemaBuilder.Dialect.QuoteForTableName(tableName, store.Configuration.Schema);
        var quotedColumnName = schemaBuilder.Dialect.QuoteForColumnName(TypeColumnName);
        var moved = 0;

        foreach (var type in types)
        {
            ArgumentNullException.ThrowIfNull(type);

            var currentAssemblyName = type.Assembly.GetName().Name;

            if (string.Equals(currentAssemblyName, legacyAssemblyName, StringComparison.Ordinal))
            {
                continue;
            }

            await using var command = schemaBuilder.Connection.CreateCommand();
            command.Transaction = schemaBuilder.Transaction;
            command.CommandText = $"UPDATE {quotedTableName} SET {quotedColumnName} = @current WHERE {quotedColumnName} = @legacy";

            AddParameter(command, "@current", $"{type.FullName}, {currentAssemblyName}");
            AddParameter(command, "@legacy", $"{type.FullName}, {legacyAssemblyName}");

            moved += await command.ExecuteNonQueryAsync();
        }

        return moved;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
