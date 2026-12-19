using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;

/// <summary>
/// Maps a capacity profile to its staff member, so a person's profile is found in one seek.
/// </summary>
public sealed class CapacityProfileIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets where the person's working time comes from.</summary>
    public string Source { get; set; }
}

/// <summary>
/// Maps <see cref="CapacityProfile"/> to <see cref="CapacityProfileIndex"/>.
/// </summary>
public sealed class CapacityProfileIndexProvider : IndexProvider<CapacityProfile>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CapacityProfileIndexProvider"/> class.
    /// </summary>
    public CapacityProfileIndexProvider()
    {
        CollectionName = ResourcePlanningConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<CapacityProfile> context)
        => context.For<CapacityProfileIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(profile => new CapacityProfileIndex
            {
                ItemId = profile.ItemId,
                StaffMemberId = profile.StaffMemberId,
                Source = profile.Source.ToString(),
            });
}

/// <summary>
/// Maps an allocation to the columns the board, the lists, the capacity service and the data set read (plan M12 K).
/// </summary>
public sealed class AllocationIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the staff member, or <see langword="null"/> for a work role.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the kind of the work.</summary>
    public string WorkItemKind { get; set; }

    /// <summary>Gets or sets the id of the work.</summary>
    public string WorkItemId { get; set; }

    /// <summary>Gets or sets the first date, at midnight UTC.</summary>
    public DateTime StartDate { get; set; }

    /// <summary>Gets or sets the last date, at midnight UTC.</summary>
    public DateTime EndDate { get; set; }

    /// <summary>Gets or sets how firmly the hours are booked.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets whether it still books time.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets whether a change of capacity took the person over it on a date of the allocation.</summary>
    public bool Conflict { get; set; }

    /// <summary>Gets or sets the key that makes booking again return it.</summary>
    public string IdempotencyKey { get; set; }

    /// <summary>Gets or sets when it was booked, in UTC.</summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Maps <see cref="Allocation"/> to <see cref="AllocationIndex"/>.
/// </summary>
public sealed class AllocationIndexProvider : IndexProvider<Allocation>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AllocationIndexProvider"/> class.
    /// </summary>
    public AllocationIndexProvider()
    {
        CollectionName = ResourcePlanningConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Allocation> context)
        => context.For<AllocationIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(allocation => new AllocationIndex
            {
                ItemId = allocation.ItemId,
                StaffMemberId = allocation.StaffMemberId,
                WorkRoleId = allocation.WorkRoleId,
                WorkItemKind = allocation.WorkItem.IsEmpty ? null : allocation.WorkItem.Kind,
                WorkItemId = allocation.WorkItem.IsEmpty ? null : allocation.WorkItem.Id,
                StartDate = AllocationDates.ToColumn(allocation.StartDate),
                EndDate = AllocationDates.ToColumn(allocation.EndDate),
                Kind = allocation.Kind.ToString(),
                Status = allocation.Status.ToString(),
                Conflict = allocation.Conflict,
                IdempotencyKey = allocation.IdempotencyKey,
                CreatedUtc = allocation.CreatedUtc,
            });
}

/// <summary>
/// Turns allocation dates into index columns: midnight UTC, so a date never moves with a time zone.
/// </summary>
public static class AllocationDates
{
    /// <summary>
    /// Gets the column value of a date.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>The date at midnight UTC.</returns>
    public static DateTime ToColumn(DateOnly date)
        => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
}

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