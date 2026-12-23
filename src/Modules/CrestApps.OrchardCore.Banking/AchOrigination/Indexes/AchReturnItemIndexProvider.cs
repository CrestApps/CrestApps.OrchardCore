using CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Indexes;

internal sealed class AchReturnItemIndexProvider : IndexProvider<AchReturnItem>
{
    // The width of the column. The list searches the first part of a longer name; the record keeps it whole.
    private const int MaxNameLength = 255;

    public AchReturnItemIndexProvider()
    {
        CollectionName = AchOriginationConstants.CollectionName;
    }

    public override void Describe(DescribeContext<AchReturnItem> context)
    {
        context
            .For<AchReturnItemIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new AchReturnItemIndex
            {
                ItemId = item.ItemId,
                Kind = item.Kind.ToString(),
                Status = item.Status.ToString(),
                TraceNumber = item.TraceNumber,
                Code = item.Code,
                Name = item.Name is { Length: > MaxNameLength } name ? name.Substring(0, MaxNameLength) : item.Name,
                FileId = item.FileId,
                SourceKind = item.SourceKind,
                AccessKey = SourceAccessFilter.KeyOf(item.SourceKind, item.AccessScope),
                ReceivedUtc = item.ReceivedUtc,
            });
    }
}
