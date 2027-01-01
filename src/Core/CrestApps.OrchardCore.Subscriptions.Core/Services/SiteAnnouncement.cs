namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// When the workflow event of a finished provisioning job is raised.
/// </summary>
internal enum SiteAnnouncement
{
    /// <summary>
    /// The site is on, or could not be created.
    /// </summary>
    Now,

    /// <summary>
    /// The site is suspended. It is announced once it is on.
    /// </summary>
    Later,

    /// <summary>
    /// The subscription has ended, or the site is gone.
    /// </summary>
    Never,
}
