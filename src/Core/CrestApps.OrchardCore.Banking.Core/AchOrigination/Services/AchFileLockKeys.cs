namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// The names of the locks of bank files.
/// </summary>
internal static class AchFileLockKeys
{
    /// <summary>
    /// Returns the lock every change of a file is made under, what the bank sent back about it included.
    /// </summary>
    /// <param name="fileId">The file's id.</param>
    /// <returns>The name.</returns>
    public static string File(string fileId)
        => "AchOrigination:File:" + fileId;
}
