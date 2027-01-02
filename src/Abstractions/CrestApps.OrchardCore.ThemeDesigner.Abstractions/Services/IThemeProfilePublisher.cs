using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Decides which profile visitors see. A profile is always published whole. Every method checks what the signed-in user
/// may do.
/// </summary>
public interface IThemeProfilePublisher
{
    /// <summary>
    /// Gets what publishing a profile would change for visitors and what stands in its way, or <see langword="null"/>
    /// when there is no such profile.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfilePublishPlan> GetPlanAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the site show a profile, in place of the one it shows now. The user stops previewing, so they see what
    /// visitors see.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="token">The token of the plan the user agreed to. When something changed since, nothing is published.
    /// <see langword="null"/> publishes in any case.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> PublishAsync(string profileId, string token = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the site show no profile: the theme as it is, with what the site has of its own. The user stops previewing, so
    /// they see what visitors see.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> UnpublishAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the published versions of a profile, newest first.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to list.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeVersionPage<ThemeProfileVersionSummary>> ListVersionsAsync(string profileId, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a published version, or <see langword="null"/>.
    /// </summary>
    /// <param name="versionId">The identifier of the version.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfileVersion> GetVersionAsync(string versionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets what restoring a version would do to the profile as it is being worked on.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ThemeProfileChange>> CompareAsync(ThemeProfileVersion version, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a profile what it was in a version, whole.
    /// </summary>
    /// <param name="versionId">The identifier of the version.</param>
    /// <param name="publish">Whether to publish it too, which also ends the user's preview.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> RestoreAsync(string versionId, bool publish, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes one item of a version back into its profile, which visitors don't see until the profile is published.
    /// </summary>
    /// <param name="versionId">The identifier of the version.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> RestoreItemAsync(string versionId, string itemId, CancellationToken cancellationToken = default);
}
