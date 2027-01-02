namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// The site that was bought with a subscription, where its subscriber reads about that subscription.
/// </summary>
public class SoldSiteLinkViewModel
{
    /// <summary>
    /// Gets or sets what the site is called.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets its address.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets whether it runs.
    /// </summary>
    public bool IsRunning { get; set; }
}
