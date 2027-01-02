using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Core.Models;

/// <summary>
/// Represents tenant provisioning settings attached to a subscription content item.
/// </summary>
public class TenantOnboardingPart : ContentPart
{
    /// <summary>
    /// Gets or sets the setup recipe name used to initialize the provisioned tenant.
    /// </summary>
    public string RecipeName { get; set; }

    /// <summary>
    /// Gets or sets the feature profile applied to the provisioned tenant.
    /// </summary>
    public string FeatureProfile { get; set; }

    /// <summary>
    /// Gets or sets the limits of the sites a parent tenant sells with the plan, by kind, such as <c>Staff</c>. A kind that is not
    /// listed has no limit.
    /// </summary>
    public Dictionary<string, long> Limits { get; set; } = [];
}
