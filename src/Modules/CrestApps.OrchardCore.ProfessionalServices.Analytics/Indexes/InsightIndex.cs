using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Indexes;

/// <summary>
/// Finds the insights by record, state and severity.
/// </summary>
public sealed class InsightIndex : MapIndex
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

internal sealed class InsightIndexProvider : IndexProvider<ProfessionalServicesInsight>
{
    public InsightIndexProvider()
    {
        CollectionName = ProfessionalServicesAnalyticsConstants.CollectionName;
    }

    public override void Describe(DescribeContext<ProfessionalServicesInsight> context)
        => context.For<InsightIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(insight => new InsightIndex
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
        const string collection = ProfessionalServicesAnalyticsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<InsightIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Kind", column => column.WithLength(30))
            .Column<string>("SubjectKind", column => column.WithLength(30))
            .Column<string>("SubjectId", column => column.WithLength(26))
            .Column<string>("AccountId", column => column.WithLength(26))
            .Column<string>("Status", column => column.WithLength(20))
            .Column<int>("Severity")
            .Column<DateTime>("LastSeenUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<InsightIndex>(table =>
        {
            table.CreateIndex("IDX_InsightIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_InsightIndex_Subject", "Kind", "SubjectKind", "SubjectId");
            table.CreateIndex("IDX_InsightIndex_Status", "Status", "Severity", "LastSeenUtc");
        }, collection: collection);
    }
}
