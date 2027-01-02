using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.OutboundRules.Migrations;

/// <summary>
/// Creates the index of the decisions. An attempt's key is unique in it, so two workers that decide about one attempt at
/// once share one record.
/// </summary>
internal sealed class OutboundDecisionMigrations : DataMigration
{
    /// <summary>
    /// Creates the table and its lookups: by attempt, by decision, the attempts to a number or a person, what
    /// administrators list, and what is past its time.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<OutboundDecisionIndex>(table => table
            .Column<string>(nameof(OutboundDecisionIndex.ItemId), column => column.WithLength(26))
            .Column<string>(nameof(OutboundDecisionIndex.AttemptKey), column => column.NotNull().Unique().WithLength(OutboundDecisionIndex.AttemptKeyLength))
            .Column<string>(nameof(OutboundDecisionIndex.SourceKey), column => column.WithLength(100))
            .Column<string>(nameof(OutboundDecisionIndex.Channel), column => column.WithLength(50))
            .Column<string>(nameof(OutboundDecisionIndex.Destination), column => column.WithLength(OutboundDecisionIndex.DestinationLength))
            .Column<string>(nameof(OutboundDecisionIndex.Party), column => column.WithLength(OutboundDecisionIndex.PartyLength))
            .Column<string>(nameof(OutboundDecisionIndex.Purpose), column => column.WithLength(100))
            .Column<int>(nameof(OutboundDecisionIndex.Outcome))
            .Column<string>(nameof(OutboundDecisionIndex.ReasonCode), column => column.WithLength(100))
            .Column<string>(nameof(OutboundDecisionIndex.RuleId), column => column.WithLength(100))
            .Column<string>(nameof(OutboundDecisionIndex.RuleSetVersion), column => column.WithLength(50))
            .Column<string>(nameof(OutboundDecisionIndex.CampaignId), column => column.WithLength(26))
            .Column<string>(nameof(OutboundDecisionIndex.SubjectKind), column => column.WithLength(100))
            .Column<string>(nameof(OutboundDecisionIndex.SubjectId), column => column.WithLength(64))
            .Column<int>(nameof(OutboundDecisionIndex.AttemptState))
            .Column<bool>(nameof(OutboundDecisionIndex.HasOverride))
            .Column<bool>(nameof(OutboundDecisionIndex.HasMissedObligation))
            .Column<DateTime>(nameof(OutboundDecisionIndex.CreatedUtc))
            .Column<DateTime?>(nameof(OutboundDecisionIndex.CountedUtc))
            .Column<DateTime?>(nameof(OutboundDecisionIndex.CountedUntilUtc)),
            collection: OutboundRulesConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<OutboundDecisionIndex>(table =>
        {
            table.CreateIndex(
                "IDX_OutboundDecisionIndex_ItemId",
                nameof(OutboundDecisionIndex.ItemId),
                "DocumentId");
            table.CreateIndex(
                "IDX_OutboundDecisionIndex_Destination",
                nameof(OutboundDecisionIndex.Destination),
                nameof(OutboundDecisionIndex.CountedUtc),
                "DocumentId");
            table.CreateIndex(
                "IDX_OutboundDecisionIndex_Party",
                nameof(OutboundDecisionIndex.Party),
                nameof(OutboundDecisionIndex.CountedUtc),
                "DocumentId");
            table.CreateIndex(
                "IDX_OutboundDecisionIndex_Created",
                nameof(OutboundDecisionIndex.CreatedUtc),
                "DocumentId");
            table.CreateIndex(
                "IDX_OutboundDecisionIndex_Outcome",
                nameof(OutboundDecisionIndex.Outcome),
                nameof(OutboundDecisionIndex.CreatedUtc),
                "DocumentId");
            table.CreateIndex(
                "IDX_OutboundDecisionIndex_Source",
                nameof(OutboundDecisionIndex.SourceKey),
                nameof(OutboundDecisionIndex.CreatedUtc),
                "DocumentId");
        },
            collection: OutboundRulesConstants.CollectionName);

        return 1;
    }
}
