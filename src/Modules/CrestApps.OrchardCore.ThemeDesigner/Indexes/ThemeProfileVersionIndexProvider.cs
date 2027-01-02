using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

internal sealed class ThemeProfileVersionIndexProvider : IndexProvider<ThemeProfileVersion>
{
    public ThemeProfileVersionIndexProvider()
    {
        CollectionName = ThemeDesignerStorage.CollectionName;
    }

    public override void Describe(DescribeContext<ThemeProfileVersion> context)
        => context
            .For<ThemeProfileVersionIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(version => new ThemeProfileVersionIndex
            {
                VersionId = version.VersionId,
                ProfileId = version.ProfileId,
                Number = version.Number,
                ItemCount = version.Items.Count,
                PublishedUtc = version.PublishedUtc,
                PublishedBy = version.PublishedBy,
            });
}
