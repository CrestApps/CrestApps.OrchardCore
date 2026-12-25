using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Rates.Core.Indexes;

/// <summary>
/// Maps a work role to its code, name and whether it is on, for lookups by code and the list.
/// </summary>
public sealed class WorkRoleIndex : CatalogItemIndex, INameAwareIndex
{
    /// <summary>
    /// Gets or sets the code, upper case.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether the role can be chosen.
    /// </summary>
    public bool Active { get; set; }
}

/// <summary>
/// Maps <see cref="WorkRole"/> to <see cref="WorkRoleIndex"/>.
/// </summary>
public sealed class WorkRoleIndexProvider : IndexProvider<WorkRole>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkRoleIndexProvider"/> class.
    /// </summary>
    public WorkRoleIndexProvider()
    {
        CollectionName = RatesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<WorkRole> context)
        => context.For<WorkRoleIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(role => new WorkRoleIndex
            {
                ItemId = role.ItemId,
                Code = WorkRoleCodes.Normalize(role.Code),
                Name = role.Name?.Length > 255 ? role.Name[..255] : role.Name,
                Active = role.Active,
            });
}
