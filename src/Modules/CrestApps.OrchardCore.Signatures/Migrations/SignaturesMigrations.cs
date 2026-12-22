using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.Signatures.Core.Indexes;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Signatures.Migrations;

/// <summary>
/// Creates the signature index tables, and the one of the queue of follow-up work.
/// </summary>
internal sealed class SignaturesMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await SignaturesIndexSchema.CreateAsync(SchemaBuilder);
        await LeasedWorkItemIndexSchema.CreateAsync(SchemaBuilder, SignatureWork.CollectionName);

        return 2;
    }

    public async Task<int> UpdateFrom1Async()
    {
        await SignaturesIndexSchema.AddSignerPartyAsync(SchemaBuilder);

        return 2;
    }
}
