using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Indexes;

/// <summary>
/// Maps registry files to <see cref="RegistryFileIndex"/>.
/// </summary>
public sealed class RegistryFileIndexProvider : IndexProvider<RegistryFile>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RegistryFileIndexProvider"/> class.
    /// </summary>
    public RegistryFileIndexProvider()
    {
        CollectionName = DncRegistryConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RegistryFile> context)
        => context.For<RegistryFileIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(file => new RegistryFileIndex
            {
                ItemId = file.ItemId,
                Status = file.Status,
                CreatedUtc = file.CreatedUtc,
            });
}
