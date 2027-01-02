namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;

/// <summary>
/// Why a registry file can't be used.
/// </summary>
public enum RegistryFileProblem
{
    /// <summary>
    /// Nothing is wrong.
    /// </summary>
    None,

    /// <summary>
    /// The uploaded file is gone.
    /// </summary>
    FileMissing,

    /// <summary>
    /// There is no number in it.
    /// </summary>
    Empty,

    /// <summary>
    /// A line isn't a number, or is cut off.
    /// </summary>
    UnreadableLine,

    /// <summary>
    /// It holds fewer or more records than the registry says.
    /// </summary>
    WrongCount,

    /// <summary>
    /// There is no full file for its changes to apply to.
    /// </summary>
    NoFullFile,

    /// <summary>
    /// A newer file is already in the copy.
    /// </summary>
    OutOfOrder,

    /// <summary>
    /// Reading it stopped on an error.
    /// </summary>
    Error,
}
