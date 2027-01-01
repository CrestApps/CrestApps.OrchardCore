using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What publishing a profile does.
/// </summary>
public sealed class ThemeProfilePublishPlan
{
    /// <summary>
    /// Gets or sets the profile.
    /// </summary>
    public ThemeProfileSummary Profile { get; set; }

    /// <summary>
    /// Gets or sets the name of the profile the site shows now, or <see langword="null"/> when it shows none.
    /// </summary>
    public string PublishedName { get; set; }

    /// <summary>
    /// Gets the name of the profile publishing takes down, or <see langword="null"/> when it takes none down: the site
    /// shows no profile, or this one already.
    /// </summary>
    public string UnpublishedName => Profile.IsPublished ? null : PublishedName;

    /// <summary>
    /// Gets the items of the profile that is taken down which visitors stop seeing: the ones this profile doesn't have, and
    /// the ones it has in another form.
    /// </summary>
    public IReadOnlyList<ThemeProfileChange> UnpublishedItems
        => UnpublishedName is null ? [] : Changes.Where(change => change.IsForVisitors && IsUnpublished(change)).ToArray();

    /// <summary>
    /// Gets what visitors see from this profile that they don't see now.
    /// </summary>
    public IReadOnlyList<ThemeProfileChange> PublishedItems
        => Changes.Where(change => change.IsForVisitors && (UnpublishedName is null || change.Status != ThemeDesignChangeStatus.Removed || !IsUnpublished(change))).ToArray();

    /// <summary>
    /// Gets what changes for everyone who uses the admin. Visitors get nothing from it, unless it is for both.
    /// </summary>
    public IReadOnlyList<ThemeProfileChange> AdminItems
        => Changes.Where(change => change.IsForAdmin).ToArray();

    /// <summary>
    /// Gets or sets everything that changes, for visitors and in the admin.
    /// </summary>
    public IReadOnlyList<ThemeProfileChange> Changes { get; set; } = [];

    /// <summary>
    /// Gets or sets why the profile can't be published.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets or sets what visitors won't see of the profile although it is published.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; set; } = [];

    /// <summary>
    /// Gets or sets what identifies this plan. Publishing with it fails when something changed since.
    /// </summary>
    public string Token { get; set; }

    /// <summary>
    /// Gets whether the profile can be published and publishing it does something.
    /// </summary>
    public bool CanPublish => Errors.Count == 0 && (Changes.Count > 0 || !Profile.IsPublished);

    // Visitors never saw an item that only left out the site's own.
    private static bool IsUnpublished(ThemeProfileChange change)
        => change.Status != ThemeDesignChangeStatus.Added && !change.WasHidden;
}
