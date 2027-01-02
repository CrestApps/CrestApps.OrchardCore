using YesSql.Sql;

namespace CrestApps.OrchardCore.TimeTracker.Core.Indexes;

/// <summary>
/// Creates the time approval index table.
/// </summary>
public static class TimeApprovalIndexSchema
{
    /// <summary>
    /// The longest person's name kept in the index.
    /// </summary>
    public const int NameLength = 255;

    /// <summary>
    /// Creates the table and its database indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = TimeTrackerConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<TimeApprovalIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("UserId", column => column.WithLength(26))
            .Column<string>("UserName", column => column.Nullable().WithLength(NameLength))
            .Column<string>("StaffMemberId", column => column.Nullable().WithLength(26))
            .Column<DateTime>("PeriodStart")
            .Column<DateTime>("PeriodEnd")
            .Column<DateTime>("PeriodStartUtc")
            .Column<DateTime>("PeriodEndUtc")
            .Column<string>("Status", column => column.WithLength(16))
            .Column<bool>("IsLocked")
            .Column<string>("ApprovalRequestId", column => column.Nullable().WithLength(26))
            .Column<DateTime>("SubmittedUtc", column => column.Nullable()),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<TimeApprovalIndex>(table =>
        {
            table.CreateIndex("IDX_TimeApprovalIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_TimeApprovalIndex_Period", "UserId", "PeriodStart", "Status");
            table.CreateIndex("IDX_TimeApprovalIndex_Staff", "StaffMemberId", "PeriodStart", "Status");
            table.CreateIndex("IDX_TimeApprovalIndex_Lock", "UserId", "IsLocked", "PeriodStartUtc", "PeriodEndUtc");
            table.CreateIndex("IDX_TimeApprovalIndex_Status", "Status", "PeriodStart");
            table.CreateIndex("IDX_TimeApprovalIndex_Request", "ApprovalRequestId");
        }, collection: collection);
    }
}
