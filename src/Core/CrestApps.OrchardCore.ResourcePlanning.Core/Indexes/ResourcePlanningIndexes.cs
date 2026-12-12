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
/// Creates the index tables of Resource Planning.
/// </summary>
public static class ResourcePlanningIndexSchema
{
    /// <summary>
    /// Creates the capacity profile table.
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
    }
}