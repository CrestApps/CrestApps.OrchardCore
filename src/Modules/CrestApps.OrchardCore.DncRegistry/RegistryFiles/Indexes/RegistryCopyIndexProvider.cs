using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Indexes;

/// <summary>
/// Maps the site's copies of registries to <see cref="RegistryCopyIndex"/>.
/// </summary>
public sealed class RegistryCopyIndexProvider : IndexProvider<RegistryCopy>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RegistryCopyIndexProvider"/> class.
    /// </summary>
    public RegistryCopyIndexProvider()
    {
        CollectionName = DncRegistryConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RegistryCopy> context)
        => context.For<RegistryCopyIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(copy => new RegistryCopyIndex
            {
                Country = copy.Country,
            });
}
