using CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Indexes;

internal sealed class AchReturnItemIndexProvider : IndexProvider<AchReturnItem>
{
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
                Name = item.Name,
                FileId = item.FileId,
                SourceKind = item.SourceKind,
                AccessKey = SourceAccessFilter.KeyOf(item.SourceKind, item.AccessScope),
                ReceivedUtc = item.ReceivedUtc,
            });
    }
}
