using CrestApps.OrchardCore.Agreements.Invoicing.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Migrations;

/// <summary>
/// Creates the table that finds what was billed of an agreement.
/// </summary>
public sealed class AgreementBillingMigrations : DataMigration
{
    /// <summary>
    /// Creates the table and its database indexes.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<AgreementBillingIndex>(table => table
            .Column<string>(nameof(AgreementBillingIndex.ItemId), column => column.WithLength(26))
            .Column<string>(nameof(AgreementBillingIndex.AccountId), column => column.Nullable().WithLength(64))
            .Column<bool>(nameof(AgreementBillingIndex.IsSettled), column => column.NotNull().WithDefault(false)),
            collection: AgreementsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<AgreementBillingIndex>(table =>
        {
            table.CreateIndex("IDX_AgreementBillingIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_AgreementBillingIndex_IsSettled", "IsSettled", "DocumentId");
        }, collection: AgreementsConstants.CollectionName);

        return 1;
    }
}
