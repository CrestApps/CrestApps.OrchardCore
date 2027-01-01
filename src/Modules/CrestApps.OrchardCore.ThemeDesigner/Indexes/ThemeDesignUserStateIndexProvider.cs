using CrestApps.OrchardCore.ThemeDesigner.Storage;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

internal sealed class ThemeDesignUserStateIndexProvider : IndexProvider<ThemeDesignUserState>
{
    public ThemeDesignUserStateIndexProvider()
    {
        CollectionName = ThemeDesignerStorage.CollectionName;
    }

    public override void Describe(DescribeContext<ThemeDesignUserState> context)
        => context
            .For<ThemeDesignUserStateIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(state => new ThemeDesignUserStateIndex
            {
                UserId = state.UserId,
            });
}
