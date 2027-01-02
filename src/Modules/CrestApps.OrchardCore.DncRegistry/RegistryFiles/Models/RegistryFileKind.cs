namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;

/// <summary>
/// What a file from a national do-not-call registry holds.
/// </summary>
public enum RegistryFileKind
{
    /// <summary>
    /// Every number of the area codes the site subscribed to.
    /// </summary>
    Full,

    /// <summary>
    /// The numbers added and removed since the last file.
    /// </summary>
    Changes,
}
