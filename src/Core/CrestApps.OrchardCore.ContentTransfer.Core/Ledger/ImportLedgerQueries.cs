using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Builds the hand-written statements of the import ledger, where a test can read the plan of what the ledger runs.
/// </summary>
public static class ImportLedgerQueries
{
    /// <summary>
    /// The parameter that holds the run's id.
    /// </summary>
    public const string RunIdParameter = "RunId";

    /// <summary>
    /// Builds the statement that counts the rows of a run by kind, outcome, reason and group.
    /// </summary>
    /// <param name="configuration">The YesSql configuration that names the table, schema, prefix and dialect.</param>
    /// <returns>The statement.</returns>
    public static string BuildTotalsSql(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var dialect = configuration.SqlDialect;
        var table = configuration.TableNameConvention.GetIndexTable(typeof(ImportLedgerEntryIndex), ImportLedgerConstants.CollectionName);
        var groups = string.Join(", ", new[]
        {
            nameof(ImportLedgerEntryIndex.SourceKind),
            nameof(ImportLedgerEntryIndex.Outcome),
            nameof(ImportLedgerEntryIndex.ReasonCode),
            nameof(ImportLedgerEntryIndex.GroupId),
        }.Select(dialect.QuoteForColumnName));

        var builder = new SqlBuilder(configuration.TablePrefix, dialect);
        builder.Select();
        builder.Selector($"{groups}, COUNT(*) AS {dialect.QuoteForColumnName(nameof(ImportLedgerTotal.Count))}");
        builder.Table(table, alias: null, configuration.Schema);
        builder.WhereAnd($"{dialect.QuoteForColumnName(nameof(ImportLedgerEntryIndex.RunId))} = @{RunIdParameter}");
        builder.GroupBy(groups);

        return builder.ToSqlString();
    }
}
