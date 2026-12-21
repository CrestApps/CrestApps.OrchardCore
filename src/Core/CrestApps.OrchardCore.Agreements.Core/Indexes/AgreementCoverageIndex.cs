using CrestApps.OrchardCore.Agreements.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Agreements.Core.Indexes;

/// <summary>
/// One row per criterion value of an agreement's coverage rules (plan M09 K), so the agreements naming a work role,
/// stage, subject value or rate card are found without reading every agreement: a rule without criteria has one row of
/// its own.
/// </summary>
public sealed class AgreementCoverageIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the agreement's account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets whether the rule covers (rather than leaves out) what it names.
    /// </summary>
    public bool Include { get; set; }

    /// <summary>
    /// Gets or sets a work role the rule names.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets a stage the rule names.
    /// </summary>
    public string TimeStageId { get; set; }

    /// <summary>
    /// Gets or sets the kind of a subject filter value the rule names, such as <c>Desk</c>.
    /// </summary>
    public string SubjectKind { get; set; }

    /// <summary>
    /// Gets or sets the subject filter value.
    /// </summary>
    public string SubjectValue { get; set; }

    /// <summary>
    /// Gets or sets the rate card the rule prices work with.
    /// </summary>
    public string RateCardId { get; set; }
}

/// <summary>
/// Indexes agreements' coverage rules: several rows per agreement, so it is listed in the multi-row index declarations.
/// </summary>
public sealed class AgreementCoverageIndexProvider : IndexProvider<Agreement>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementCoverageIndexProvider"/> class.
    /// </summary>
    public AgreementCoverageIndexProvider()
    {
        CollectionName = AgreementsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Agreement> context)
        => context.For<AgreementCoverageIndex>()
            .ExclusiveToDocumentType()
            .Map(agreement => RowsOf(agreement));

    /// <summary>
    /// Gives the index rows of an agreement's coverage rules.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>The rows.</returns>
    public static IEnumerable<AgreementCoverageIndex> RowsOf(Agreement agreement)
    {
        foreach (var rule in agreement.CoverageRules ?? [])
        {
            AgreementCoverageIndex Row() => new()
            {
                AgreementId = agreement.ItemId,
                AccountId = agreement.AccountId,
                Include = rule.Include,
                RateCardId = Cut(rule.RateCardId, 26),
            };

            var any = false;

            foreach (var roleId in rule.WorkRoleIds ?? [])
            {
                var row = Row();
                row.WorkRoleId = Cut(roleId, 26);
                any = true;
                yield return row;
            }

            foreach (var stageId in rule.TimeStageIds ?? [])
            {
                var row = Row();
                row.TimeStageId = Cut(stageId, 26);
                any = true;
                yield return row;
            }

            foreach (var filter in rule.SubjectFilters ?? [])
            {
                foreach (var value in filter.Values ?? [])
                {
                    var row = Row();
                    row.SubjectKind = Cut(filter.Kind, 64);
                    row.SubjectValue = Cut(value, 255);
                    any = true;
                    yield return row;
                }
            }

            if (!any)
            {
                yield return Row();
            }
        }
    }

    private static string Cut(string value, int length)
        => value?.Length > length ? value[..length] : value;
}

/// <summary>
/// Creates the coverage index table.
/// </summary>
public static class AgreementCoverageIndexSchema
{
    /// <summary>
    /// Creates the table and its database indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = AgreementsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<AgreementCoverageIndex>(table => table
            .Column<string>("AgreementId", column => column.WithLength(26))
            .Column<string>("AccountId", column => column.Nullable().WithLength(64))
            .Column<bool>("Include", column => column.Nullable())
            .Column<string>("WorkRoleId", column => column.Nullable().WithLength(26))
            .Column<string>("TimeStageId", column => column.Nullable().WithLength(26))
            .Column<string>("SubjectKind", column => column.Nullable().WithLength(64))
            .Column<string>("SubjectValue", column => column.Nullable().WithLength(255))
            .Column<string>("RateCardId", column => column.Nullable().WithLength(26)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AgreementCoverageIndex>(table =>
        {
            table.CreateIndex("IDX_AgreementCoverageIndex_Agreement", "AgreementId");
            table.CreateIndex("IDX_AgreementCoverageIndex_Account", "AccountId", "Include");
            table.CreateIndex("IDX_AgreementCoverageIndex_WorkRole", "WorkRoleId");
            table.CreateIndex("IDX_AgreementCoverageIndex_Stage", "TimeStageId");
            table.CreateIndex("IDX_AgreementCoverageIndex_Subject", "SubjectKind", "SubjectValue");
            table.CreateIndex("IDX_AgreementCoverageIndex_RateCard", "RateCardId");
        }, collection: collection);
    }
}