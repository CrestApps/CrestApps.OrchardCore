using YesSql.Sql;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;

/// <summary>
/// Creates the index tables of Resource Planning.
/// </summary>
public static class ResourcePlanningIndexSchema
{
    /// <summary>
    /// Creates the capacity profile and allocation tables.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = ResourcePlanningConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<CapacityProfileIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("StaffMemberId", column => column.Nullable().WithLength(26))
            .Column<string>("Source", column => column.Nullable().WithLength(20)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<CapacityProfileIndex>(table =>
        {
            table.CreateIndex("IDX_CapacityProfileIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_CapacityProfileIndex_Staff", "StaffMemberId");
        }, collection: collection);
        await schemaBuilder.CreateMapIndexTableAsync<AllocationIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("StaffMemberId", column => column.Nullable().WithLength(26))
            .Column<string>("WorkRoleId", column => column.Nullable().WithLength(26))
            .Column<string>("WorkItemKind", column => column.Nullable().WithLength(50))
            .Column<string>("WorkItemId", column => column.Nullable().WithLength(50))
            .Column<DateTime>("StartDate")
            .Column<DateTime>("EndDate")
            .Column<string>("Kind", column => column.Nullable().WithLength(10))
            .Column<string>("Status", column => column.Nullable().WithLength(10))
            .Column<bool>("Conflict", column => column.WithDefault(false))
            .Column<string>("IdempotencyKey", column => column.Nullable().WithLength(255))
            .Column<DateTime>("CreatedUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AllocationIndex>(table =>
        {
            table.CreateIndex("IDX_AllocationIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_AllocationIndex_Staff", "StaffMemberId", "Status", "StartDate", "EndDate");
            table.CreateIndex("IDX_AllocationIndex_Role", "WorkRoleId", "Status", "StartDate");
            table.CreateIndex("IDX_AllocationIndex_WorkItem", "WorkItemKind", "WorkItemId", "Status");
            table.CreateIndex("IDX_AllocationIndex_Key", "IdempotencyKey");
        }, collection: collection);
    }
}
