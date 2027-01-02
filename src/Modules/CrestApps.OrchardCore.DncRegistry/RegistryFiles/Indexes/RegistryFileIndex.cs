using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Indexes;

/// <summary>
/// Finds registry files by their id and their status.
/// </summary>
public sealed class RegistryFileIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the file's id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets where the file is on its way into the copy.
    /// </summary>
    public RegistryFileStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when the file was uploaded.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
