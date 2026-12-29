using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

internal sealed class ThemeProfileIndexProvider : IndexProvider<ThemeProfile>
{
    public ThemeProfileIndexProvider()
    {
        CollectionName = ThemeDesignerStorage.CollectionName;
    }

    public override void Describe(DescribeContext<ThemeProfile> context)
        => context
            .For<ThemeProfileIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(profile => new ThemeProfileIndex
            {
                ProfileId = profile.ProfileId,
                Name = profile.Name,
            });
}
