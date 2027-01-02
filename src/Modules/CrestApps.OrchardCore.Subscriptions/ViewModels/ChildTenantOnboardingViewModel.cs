using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// What the sites of a plan start from and which features they may use, in a parent tenant.
/// </summary>
public class ChildTenantOnboardingViewModel
{
    /// <summary>
    /// Gets or sets the setup recipe.
    /// </summary>
    public string RecipeName { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the feature profile, or <see langword="null"/>.
    /// </summary>
    public string FeatureProfile { get; set; }

    /// <summary>
    /// Gets or sets the limits.
    /// </summary>
    public IList<ChildTenantPlanLimitViewModel> Limits { get; set; } = [];

    /// <summary>
    /// Gets or sets the recipes to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Recipes { get; set; } = [];

    /// <summary>
    /// Gets or sets the feature profiles to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> FeatureProfiles { get; set; } = [];
}
