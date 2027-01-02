using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A profile that is about to be published.
/// </summary>
public sealed class ThemeProfilePublishingContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeProfilePublishingContext"/> class.
    /// </summary>
    /// <param name="before">What the site shows, empty when no profile is published.</param>
    /// <param name="after">What the site would show.</param>
    public ThemeProfilePublishingContext(ThemeProfileContent before, ThemeProfileContent after)
    {
        Before = before;
        After = after;
    }

    /// <summary>
    /// Gets what the site shows, empty when no profile is published.
    /// </summary>
    public ThemeProfileContent Before { get; }

    /// <summary>
    /// Gets what the site would show.
    /// </summary>
    public ThemeProfileContent After { get; }

    /// <summary>
    /// Gets why the profile can't be published. It is only published when it stays empty.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets what visitors won't see of the profile, or not as it is meant. It doesn't keep the profile from being published.
    /// </summary>
    public List<string> Warnings { get; } = [];

    /// <summary>
    /// Gets whether the change is made for the signed-in user, whose permissions count. It isn't when a recipe makes it.
    /// </summary>
    public bool ChecksPermissions { get; init; } = true;

    /// <summary>
    /// Gets the starter design the profile was made from, or <see langword="null"/>.
    /// </summary>
    public ThemeProfileStarterDesign StarterDesign { get; init; }
}
