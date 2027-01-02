namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// How far a restore is.
/// </summary>
public enum SiteRestoreStage
{
    /// <summary>
    /// It hasn't begun.
    /// </summary>
    Waiting,

    /// <summary>
    /// The database is brought back and compared.
    /// </summary>
    Database,

    /// <summary>
    /// The files are brought back.
    /// </summary>
    Files,

    /// <summary>
    /// The site is moved to the restored copy.
    /// </summary>
    Switching,

    /// <summary>
    /// It is done.
    /// </summary>
    Done,
}
