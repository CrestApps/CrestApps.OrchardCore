using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Proposals.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Proposals.Migrations;

/// <summary>
/// Creates the index of the estimates that are proposals.
/// </summary>
public sealed class ProposalMigrations : DataMigration
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<ProposalIndex>(table => table
            .Column<string>(nameof(ProposalIndex.ItemId), column => column.WithLength(ProposalIndexProvider.IdLength))
            .Column<bool>(nameof(ProposalIndex.IsOpen), column => column.NotNull().WithDefault(false))
            .Column<DateTime>(nameof(ProposalIndex.NextAttemptUtc), column => column.Nullable())
            .Column<string>(nameof(ProposalIndex.AgreementId), column => column.Nullable().WithLength(ProposalIndexProvider.IdLength))
            .Column<string>(nameof(ProposalIndex.RenewsAgreementId), column => column.Nullable().WithLength(ProposalIndexProvider.IdLength))
            .Column<string>(nameof(ProposalIndex.WaiverRequestId), column => column.Nullable().WithLength(ProposalIndexProvider.IdLength))
            .Column<string>(nameof(ProposalIndex.SignerEmail), column => column.Nullable().WithLength(ProposalIndexProvider.EmailLength))
            .Column<string>(nameof(ProposalIndex.SignerParty), column => column.Nullable().WithLength(ProposalIndexProvider.PartyLength)),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ProposalIndex>(table =>
        {
            table.CreateIndex("IDX_ProposalIndex_NextAttempt", nameof(ProposalIndex.NextAttemptUtc), "DocumentId");
            table.CreateIndex("IDX_ProposalIndex_Agreement", nameof(ProposalIndex.AgreementId), "DocumentId");
            table.CreateIndex("IDX_ProposalIndex_Renews", nameof(ProposalIndex.RenewsAgreementId), nameof(ProposalIndex.IsOpen), "DocumentId");
            table.CreateIndex("IDX_ProposalIndex_WaiverRequest", nameof(ProposalIndex.WaiverRequestId), "DocumentId");
            table.CreateIndex("IDX_ProposalIndex_SignerEmail", nameof(ProposalIndex.SignerEmail), "DocumentId");
            table.CreateIndex("IDX_ProposalIndex_SignerParty", nameof(ProposalIndex.SignerParty), "DocumentId");
        }, collection: InvoicingConstants.CollectionName);

        return 1;
    }
}
