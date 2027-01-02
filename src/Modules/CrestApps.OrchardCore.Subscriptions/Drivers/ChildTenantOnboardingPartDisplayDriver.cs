using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// Chooses what the sites of a plan start from and which features they may use, in a parent tenant. Only what the parent's policy
/// allows is offered.
/// </summary>
public sealed class ChildTenantOnboardingPartDisplayDriver : ContentPartDisplayDriver<TenantOnboardingPart>
{
    private readonly SoldChildTenants _children;
    private readonly ISetupService _setupService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantOnboardingPartDisplayDriver"/> class.
    /// </summary>
    /// <param name="children">The child tenants a parent tenant sells.</param>
    /// <param name="setupService">The setup service, for the names of the recipes.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChildTenantOnboardingPartDisplayDriver(
        SoldChildTenants children,
        ISetupService setupService,
        IStringLocalizer<ChildTenantOnboardingPartDisplayDriver> stringLocalizer)
    {
        _children = children;
        _setupService = setupService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(TenantOnboardingPart part, BuildPartEditorContext context)
        => Initialize<ChildTenantOnboardingViewModel>("ChildTenantOnboardingPart_Edit", async model =>
        {
            var names = (await _setupService.GetSetupRecipesAsync()).ToLookup(recipe => recipe.Name, recipe => recipe.DisplayName, StringComparer.Ordinal);

            model.RecipeName = part.RecipeName;
            model.Recipes = [.. (await _children.GetRecipeNamesAsync()).Select(name => new SelectListItem(names[name].FirstOrDefault(title => !string.IsNullOrEmpty(title)) ?? name, name))];
            model.FeatureProfile = part.FeatureProfile;
            model.FeatureProfiles = [.. (await _children.GetFeatureProfilesAsync()).Select(profile => new SelectListItem(string.IsNullOrEmpty(profile.Name) ? profile.Id : profile.Name, profile.Id))];
        }).Location("Content:5");

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(TenantOnboardingPart part, UpdatePartEditorContext context)
    {
        var model = new ChildTenantOnboardingViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (!(await _children.GetRecipeNamesAsync()).Contains(model.RecipeName, StringComparer.Ordinal))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.RecipeName), S["Select one of the available setup recipes."]);
        }

        if (!string.IsNullOrEmpty(model.FeatureProfile) && !(await _children.GetFeatureProfilesAsync()).Any(profile => string.Equals(profile.Id, model.FeatureProfile, StringComparison.Ordinal)))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.FeatureProfile), S["Select one of the available feature profiles."]);
        }

        part.RecipeName = model.RecipeName;
        part.FeatureProfile = string.IsNullOrEmpty(model.FeatureProfile) ? null : model.FeatureProfile;

        return Edit(part, context);
    }
}
