namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// What a buyer asks for when they buy a tenant: its name, where it answers, and what it is set up with.
/// </summary>
public sealed class TenantPurchaseRequest
{
    /// <summary>
    /// Gets or sets the tenant's name.
    /// </summary>
    public string TenantName { get; set; }

    /// <summary>
    /// Gets or sets the URL prefix the tenant answers on.
    /// </summary>
    public string Prefix { get; set; }

    /// <summary>
    /// Gets or sets the host names the tenant answers on.
    /// </summary>
    public string[] Domains { get; set; } = [];

    /// <summary>
    /// Gets or sets the setup recipe.
    /// </summary>
    public string RecipeName { get; set; }

    /// <summary>
    /// Gets or sets the feature profile that limits which features the tenant may enable.
    /// </summary>
    public string FeatureProfile { get; set; }

    /// <summary>
    /// Gets or sets the user who buys the site, when known. A name under or above the host of another site of the same
    /// buyer is theirs to take.
    /// </summary>
    public string OwnerId { get; set; }
}
