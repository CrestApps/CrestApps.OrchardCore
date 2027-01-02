using CrestApps.OrchardCore.Inventory.Core.Models;
using OrchardCore.ContentManagement;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

/// <summary>
/// Indexes the published accounts whose supplier part says they are suppliers.
/// </summary>
public sealed class SupplierIndexProvider : IndexProvider<ContentItem>
{
    /// <summary>
    /// The longest name kept in the index.
    /// </summary>
    public const int NameLength = 255;

    /// <summary>
    /// The longest supplier code kept in the index.
    /// </summary>
    public const int CodeLength = 50;

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ContentItem> context)
        => context.For<SupplierIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .When(item => item.Published && item.TryGet<SupplierPart>(out var part) && part.IsSupplier)
            .Map(item => new SupplierIndex
            {
                AccountContentItemId = item.ContentItemId,
                Name = StringTruncation.Truncate(item.DisplayText, NameLength),
                SupplierCode = StringTruncation.TruncateOrNull(item.GetOrCreate<SupplierPart>().SupplierCode?.Trim(), CodeLength),
            });
}
