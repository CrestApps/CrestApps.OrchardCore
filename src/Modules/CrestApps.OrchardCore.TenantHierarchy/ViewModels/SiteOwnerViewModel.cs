namespace CrestApps.OrchardCore.TenantHierarchy.ViewModels;

/// <summary>
/// The model of the page that tells the person who runs a child tenant why they can't reach it.
/// </summary>
public class SiteOwnerViewModel
{
    /// <summary>
    /// Gets or sets the name of the child tenant; <see langword="null"/> when it is not the signed-in user's.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the address of the child tenant when it runs.
    /// </summary>
    public string SiteUrl { get; set; }

    /// <summary>
    /// Gets or sets the page about what the child tenant belongs to, such as its subscription.
    /// </summary>
    public string DetailsUrl { get; set; }

    /// <summary>
    /// Gets or sets the name of this site, whose people can help.
    /// </summary>
    public string SiteName { get; set; }
}
