namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Publishes the signed-in user's theme draft, whole or some changes of it. Changes that depend on each other are
/// published together, everything is checked before anything is applied, and what a publish replaces goes to the
/// history.
/// </summary>
public interface IThemeDesignPublisher
{
    /// <summary>
    /// Works out what publishing would do.
    /// </summary>
    /// <param name="keys">The <see cref="ThemeDesignChange.Key"/> of each change to publish, or <see langword="null"/>
    /// for the whole draft.</param>
    Task<ThemeDesignPublishPlan> GetPlanAsync(IReadOnlyCollection<string> keys = null);

    /// <summary>
    /// Publishes the whole draft. It is refused when that would overwrite a version that went live after the draft
    /// change was started; the user then has to confirm it on the review page.
    /// </summary>
    Task<ThemeDesignResult> PublishAsync();

    /// <summary>
    /// Publishes the changes of a plan the user reviewed.
    /// </summary>
    /// <param name="keys">The keys the plan was made for, or <see langword="null"/> for the whole draft.</param>
    /// <param name="token">The plan's <see cref="ThemeDesignPublishPlan.Token"/>.</param>
    Task<ThemeDesignResult> PublishAsync(IReadOnlyCollection<string> keys, string token);
}
