using YesSql.Sql;

namespace CrestApps.OrchardCore.Approvals.Core.Indexes;

/// <summary>
/// Creates the table of <see cref="ApprovalDelegationIndex"/>, for the migration and for tests.
/// </summary>
public static class ApprovalDelegationIndexSchema
{
    /// <summary>
    /// Creates the table and its indexes in the Approvals collection.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<ApprovalDelegationIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("DelegatorUserId", column => column.WithLength(255))
            .Column<string>("DelegateUserId", column => column.WithLength(255))
            .Column<string>("StartsOn", column => column.WithLength(10))
            .Column<string>("EndsOn", column => column.WithLength(10))
            .Column<DateTime>("CreatedUtc"),
            collection: ApprovalsConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<ApprovalDelegationIndex>(table => table
            .CreateIndex("IDX_ApprovalDelegationIndex_ItemId", "ItemId", "DocumentId"),
            collection: ApprovalsConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<ApprovalDelegationIndex>(table => table
            .CreateIndex("IDX_ApprovalDelegationIndex_Delegator", "DelegatorUserId", "EndsOn", "DocumentId"),
            collection: ApprovalsConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<ApprovalDelegationIndex>(table => table
            .CreateIndex("IDX_ApprovalDelegationIndex_Delegate", "DelegateUserId", "EndsOn", "DocumentId"),
            collection: ApprovalsConstants.CollectionName);
    }
}
