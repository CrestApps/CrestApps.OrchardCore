using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

internal sealed class ThemeDesignVersionIndexProvider : IndexProvider<ThemeDesignVersion>
{
    public ThemeDesignVersionIndexProvider()
    {
        CollectionName = ThemeDesignerStorage.CollectionName;
    }

    public override void Describe(DescribeContext<ThemeDesignVersion> context)
        => context
            .For<ThemeDesignVersionIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(version => new ThemeDesignVersionIndex
            {
                VersionId = version.VersionId,
                ItemKey = ThemeDesignVersionIndex.GetItemKey(version.Kind, version.Name),
                Removed = version.Removed,
                Fingerprint = version.Fingerprint,
                Source = version.Source.ToString(),
                RecordedUtc = version.RecordedUtc,
                UserName = version.UserName,
                Length = version.GetText()?.Length ?? 0,
            });
}
