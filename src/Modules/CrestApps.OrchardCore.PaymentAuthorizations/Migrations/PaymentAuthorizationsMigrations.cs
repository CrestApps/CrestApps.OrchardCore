using CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Migrations;

/// <summary>
/// Creates the index tables of the authorizations, and the one of the queue of observers.
/// </summary>
internal sealed class PaymentAuthorizationsMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await PaymentAuthorizationsIndexSchema.CreateAsync(SchemaBuilder);
        await LeasedWorkItemIndexSchema.CreateAsync(SchemaBuilder, PaymentAuthorizationWork.CollectionName);

        return 1;
    }
}
