using System.Globalization;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Indexes;

internal sealed class AchOriginatedFileIndexProvider : IndexProvider<AchOriginatedFile>
{
    public AchOriginatedFileIndexProvider()
    {
        CollectionName = AchOriginationConstants.CollectionName;
    }

    public override void Describe(DescribeContext<AchOriginatedFile> context)
    {
        context
            .For<AchOriginatedFileIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(file => new AchOriginatedFileIndex
            {
                ItemId = file.ItemId,
                ProfileId = file.ProfileId,
                OwnerKind = file.OwnerKind,
                GroupId = file.GroupId,
                SourceKind = file.SourceKind,
                AccessKey = SourceAccessFilter.KeyOf(file.SourceKind, file.AccessScope),
                Status = file.Status.ToString(),
                FileName = file.FileName,
                OriginKey = file.OriginKey,
                CreationDate = file.CreationDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ContentHash = file.ContentHash,
                CreatedUtc = file.CreatedUtc,
            });
    }
}
