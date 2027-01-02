namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;

/// <summary>
/// Where a registry file is on its way into the copy.
/// </summary>
public enum RegistryFileStatus
{
    /// <summary>
    /// It waits to be read.
    /// </summary>
    Waiting,

    /// <summary>
    /// Its numbers are being read.
    /// </summary>
    Loading,

    /// <summary>
    /// Its numbers are in the copy.
    /// </summary>
    Loaded,

    /// <summary>
    /// It can't be used, and trying again won't help.
    /// </summary>
    Refused,

    /// <summary>
    /// Reading it stopped on an error and is tried again.
    /// </summary>
    Failed,
}
