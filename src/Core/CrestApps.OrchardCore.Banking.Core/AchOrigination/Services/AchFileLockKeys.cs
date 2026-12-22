namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// The names of the locks of bank files.
/// </summary>
internal static class AchFileLockKeys
{
    /// <summary>
    /// The lock returns and notices of change are taken in and changed under, one at a time. It is always taken before
    /// the locks of files.
    /// </summary>
    public const string Returns = "AchOrigination:Returns";

    /// <summary>
    /// Returns the lock every change of a file is made under, what the bank sent back about it included.
    /// </summary>
    /// <param name="fileId">The file's id.</param>
    /// <returns>The name.</returns>
    public static string File(string fileId)
        => "AchOrigination:File:" + fileId;
}
