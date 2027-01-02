using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

internal sealed class ThemeProfileItemVersionIndexProvider : IndexProvider<ThemeProfileItemVersion>
{
    public ThemeProfileItemVersionIndexProvider()
    {
        CollectionName = ThemeDesignerStorage.CollectionName;
    }

    public override void Describe(DescribeContext<ThemeProfileItemVersion> context)
        => context
            .For<ThemeProfileItemVersionIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(version => new ThemeProfileItemVersionIndex
            {
                VersionId = version.VersionId,
                ProfileId = version.ProfileId,
                ItemId = version.Item.ItemId,
                Name = version.Item.Name,
                Hidden = version.Item.Hidden,
                Fingerprint = version.Item.GetFingerprint(),
                Source = version.Source.ToString(),
                RecordedUtc = version.RecordedUtc,
                UserName = version.UserName,
                Length = (version.Item.Content ?? version.Item.Resource?.Content)?.Length ?? 0,
            });
}
