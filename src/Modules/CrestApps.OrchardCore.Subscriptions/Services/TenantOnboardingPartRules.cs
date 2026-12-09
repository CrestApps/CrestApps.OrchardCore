using OrchardCore.Environment.Shell;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// The rules of a site plan's Tenant Onboarding part, shared by its editors (<c>TenantOnboardingPartDisplayDriver</c>,
/// <c>FeatureProfilesTenantOnboardingPartDisplayDriver</c>) and <c>setProductSiteSetup</c>: a site is set up with one of
/// the setup recipes, and may be limited to one of the feature profiles.
/// </summary>
internal static class TenantOnboardingPartRules
{
    /// <summary>
    /// Lists the setup recipes a site can be set up with, by name, with their display names.
    /// </summary>
    /// <param name="setupService">The setup service.</param>
    public static async Task<IReadOnlyList<(string Name, string DisplayName)>> GetRecipesAsync(ISetupService setupService)
        => [.. (await setupService.GetSetupRecipesAsync()).Select(recipe => (recipe.Name, recipe.DisplayName))];

    /// <summary>
    /// Gets whether a recipe is one of the setup recipes.
    /// </summary>
    /// <param name="recipes">The setup recipes, from <see cref="GetRecipesAsync"/>.</param>
    /// <param name="recipeName">The recipe's name.</param>
    public static bool IsRecipe(IEnumerable<(string Name, string DisplayName)> recipes, string recipeName)
        => !string.IsNullOrEmpty(recipeName) && recipes.Any(recipe => recipe.Name == recipeName);

    /// <summary>
    /// Lists the feature profiles a site can be limited to, by id, with their names.
    /// </summary>
    /// <param name="featureProfilesService">The feature profiles service.</param>
    public static async Task<IReadOnlyList<(string Id, string Name)>> GetFeatureProfilesAsync(IFeatureProfilesService featureProfilesService)
        => [.. (await featureProfilesService.GetFeatureProfilesAsync()).Values.Select(profile => (profile.Id, profile.Name))];

    /// <summary>
    /// Gets whether a feature profile is allowed: none, or one of the feature profiles.
    /// </summary>
    /// <param name="profiles">The feature profiles, from <see cref="GetFeatureProfilesAsync"/>.</param>
    /// <param name="featureProfile">The profile's id, or <see langword="null"/> for none.</param>
    public static bool IsFeatureProfile(IEnumerable<(string Id, string Name)> profiles, string featureProfile)
        => string.IsNullOrEmpty(featureProfile) || profiles.Any(profile => profile.Id == featureProfile);
}
