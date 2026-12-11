using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Environment.Shell;
using OrchardCore.Security.Permissions;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.Subscriptions.AI;

/// <summary>
/// Sets how the sites a plan sells are set up, as the plan's Tenant Onboarding card does, with its rules
/// (<see cref="TenantOnboardingPartRules"/>): the setup recipe each new site is created from, which is required and
/// must be one of the setup recipes, and, when the Feature Profiles feature is on, the feature profile that limits what
/// the site can turn on. Sites already bought keep the recipe and profile they were bought with. Fields left out keep
/// their values. It needs <c>EditContent</c> on the plan, as the product editor, and publishes the change unless asked to save a draft (<see cref="ProductChangeService"/>).
/// </summary>
internal sealed class SetProductSiteSetupTool : SubscriptionsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductSiteSetup";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The site plan's content item id, from listProducts." },
            "recipeName": { "type": "string", "description": "The name of the setup recipe each new site is created from; a wrong name is refused with the list of setup recipes. Left out keeps it." },
            "featureProfile": { "type": ["string", "null"], "description": "The id of the feature profile that limits what each new site can turn on, when the Feature Profiles feature is on; null for none. Left out keeps it." },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets the setup recipe and feature profile of the sites a plan sells. Fields left out keep their values; sites already bought keep theirs.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var products = ProductChangeService.From(services);
        var (latest, type, error) = await products.LoadAsync(ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (!ProductChangeService.HasPart(type, nameof(TenantOnboardingPart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Tenant Onboarding part, so its products don't sell sites. Add the part to the content type first.";
        }

        var current = latest.TryGet<TenantOnboardingPart>(out var currentPart) ? currentPart : new TenantOnboardingPart();
        var recipeName = arguments.ContainsKey("recipeName") ? ReadString(arguments, "recipeName") : current.RecipeName;
        var featureProfile = current.FeatureProfile;
        var recipes = await TenantOnboardingPartRules.GetRecipesAsync(services.GetRequiredService<ISetupService>());

        if (string.IsNullOrEmpty(recipeName))
        {
            return $"Nothing was changed: a site plan needs a setup recipe. The setup recipes are: {Describe(recipes)}.";
        }

        if (!TenantOnboardingPartRules.IsRecipe(recipes, recipeName))
        {
            return $"Nothing was changed: '{recipeName}' is not a setup recipe. The setup recipes are: {Describe(recipes)}.";
        }

        if (arguments.ContainsKey("featureProfile"))
        {
            if (services.GetService<IFeatureProfilesService>() is not { } featureProfilesService)
            {
                return "Nothing was changed: feature profiles can only be set while the Feature Profiles feature is on.";
            }

            featureProfile = ReadString(arguments, "featureProfile");
            var profiles = await TenantOnboardingPartRules.GetFeatureProfilesAsync(featureProfilesService);

            if (!TenantOnboardingPartRules.IsFeatureProfile(profiles, featureProfile))
            {
                return profiles.Count == 0
                    ? $"Nothing was changed: there is no feature profile '{featureProfile}', and none has been made yet."
                    : $"Nothing was changed: there is no feature profile '{featureProfile}'. The feature profiles are: {string.Join(", ", profiles.Select(profile => $"{profile.Id} ({profile.Name})"))}.";
            }
        }

        var (item, published, saveError) = await products.SaveAsync(caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<TenantOnboardingPart>(part =>
            {
                part.RecipeName = recipeName;
                part.FeatureProfile = featureProfile;
            }));

        if (item is null)
        {
            return saveError;
        }

        var saved = item.TryGet<TenantOnboardingPart>(out var savedPart) ? savedPart : new TenantOnboardingPart();

        return Json(new
        {
            contentItemId = item.ContentItemId,
            plan = item.DisplayText,
            recipeName = saved.RecipeName,
            recipe = recipes.FirstOrDefault(recipe => recipe.Name == saved.RecipeName).DisplayName,
            featureProfile = string.IsNullOrEmpty(saved.FeatureProfile) ? null : saved.FeatureProfile,
            published,
            message = (published ? "The site setup was saved and published." : "The site setup was saved in a draft; new sites use it once the plan is published.")
                + " Sites already bought keep the setup they were bought with.",
        });
    }

    private static string Describe(IEnumerable<(string Name, string DisplayName)> recipes)
        => recipes.Any()
            ? string.Join(", ", recipes.Select(recipe => $"{recipe.Name} ({recipe.DisplayName})"))
            : "none";
}
