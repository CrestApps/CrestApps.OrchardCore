using CrestApps.OrchardCore.Psa.Analytics.Insights;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Psa.Analytics.Indexes;

/// <summary>
/// Finds the insights by record, state and severity.
/// </summary>
public sealed class PsaInsightIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the ID of the insight.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the insight.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the insight is about.
    /// </summary>
    public string SubjectKind { get; set; }

    /// <summary>
    /// Gets or sets the ID of the record.
    /// </summary>
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets the account of the record.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets where the insight stands.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets how much the insight matters, as a number: the higher, the more.
    /// </summary>
    public int Severity { get; set; }

    /// <summary>
    /// Gets or sets when the detection last found the signal, in UTC.
    /// </summary>
    public DateTime LastSeenUtc { get; set; }
}

internal sealed class PsaInsightIndexProvider : IndexProvider<PsaInsight>
{
    public PsaInsightIndexProvider()
    {
        CollectionName = PsaAnalyticsConstants.CollectionName;
    }

    public override void Describe(DescribeContext<PsaInsight> context)
        => context.For<PsaInsightIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(insight => new PsaInsightIndex
            {
                ItemId = insight.ItemId,
                Kind = insight.Kind.ToString(),
                SubjectKind = insight.SubjectKind,
                SubjectId = insight.SubjectId,
                AccountId = insight.AccountId,
                Status = insight.Status.ToString(),
                Severity = (int)insight.Severity,
                LastSeenUtc = insight.LastSeenUtc,
            });

    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        const string collection = PsaAnalyticsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<PsaInsightIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Kind", column => column.WithLength(30))
            .Column<string>("SubjectKind", column => column.WithLength(30))
            .Column<string>("SubjectId", column => column.WithLength(26))
            .Column<string>("AccountId", column => column.WithLength(26))
            .Column<string>("Status", column => column.WithLength(20))
            .Column<int>("Severity")
            .Column<DateTime>("LastSeenUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<PsaInsightIndex>(table =>
        {
            table.CreateIndex("IDX_PsaInsightIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_PsaInsightIndex_Subject", "Kind", "SubjectKind", "SubjectId");
            table.CreateIndex("IDX_PsaInsightIndex_Status", "Status", "Severity", "LastSeenUtc");
        }, collection: collection);
    }
}
