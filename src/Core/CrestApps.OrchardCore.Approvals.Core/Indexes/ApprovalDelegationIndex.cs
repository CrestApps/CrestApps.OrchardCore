using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Approvals.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Approvals.Core.Indexes;

/// <summary>
/// Finds approval delegations by delegator, delegate and days. The days are written <c>yyyy-MM-dd</c>, so they sort
/// and compare as text, with no time zone to shift them.
/// </summary>
public sealed class ApprovalDelegationIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the delegator's user id.
    /// </summary>
    public string DelegatorUserId { get; set; }

    /// <summary>
    /// Gets or sets the delegate's user id.
    /// </summary>
    public string DelegateUserId { get; set; }

    /// <summary>
    /// Gets or sets the first day, <c>yyyy-MM-dd</c>.
    /// </summary>
    public string StartsOn { get; set; }

    /// <summary>
    /// Gets or sets the last day, <c>yyyy-MM-dd</c>.
    /// </summary>
    public string EndsOn { get; set; }

    /// <summary>
    /// Gets or sets when it was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Writes a day as the index keeps it.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns><c>yyyy-MM-dd</c>.</returns>
    public static string Day(DateOnly day)
        => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Maps approval delegations to <see cref="ApprovalDelegationIndex"/>.
/// </summary>
public sealed class ApprovalDelegationIndexProvider : IndexProvider<ApprovalDelegation>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationIndexProvider"/> class.
    /// </summary>
    public ApprovalDelegationIndexProvider()
    {
        CollectionName = ApprovalsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ApprovalDelegation> context)
        => context
            .For<ApprovalDelegationIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(delegation => new ApprovalDelegationIndex
            {
                ItemId = delegation.ItemId,
                DelegatorUserId = delegation.DelegatorUserId,
                DelegateUserId = delegation.DelegateUserId,
                StartsOn = ApprovalDelegationIndex.Day(delegation.StartsOn),
                EndsOn = ApprovalDelegationIndex.Day(delegation.EndsOn),
                CreatedUtc = delegation.CreatedUtc,
            });
}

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
