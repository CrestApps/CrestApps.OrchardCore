using CrestApps.OrchardCore.Stripe.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Stripe.Migrations;

/// <summary>
/// Creates the table that finds the Stripe customer of a party.
/// </summary>
internal sealed class StripePartyCustomerMigrations : DataMigration
{
    /// <summary>
    /// Creates the index table.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<StripePartyCustomerIndex>(table => table
            .Column<string>("OwnerKind", column => column.WithLength(64))
            .Column<string>("OwnerId", column => column.WithLength(255))
            .Column<bool>("IsLive")
        );

        await SchemaBuilder.AlterIndexTableAsync<StripePartyCustomerIndex>(table => table
            .CreateIndex("IDX_StripePartyCustomerIndex_Owner", "DocumentId", "OwnerId", "OwnerKind", "IsLive")
        );

        return 1;
    }
}
