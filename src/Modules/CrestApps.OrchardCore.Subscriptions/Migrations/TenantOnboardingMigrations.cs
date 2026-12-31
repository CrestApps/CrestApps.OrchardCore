using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Subscriptions.Migrations;

/// <summary>
/// Adds the content definition metadata for tenant onboarding subscriptions, and keeps the onboarding settings of a store
/// that already sold sites.
/// </summary>
internal sealed class TenantOnboardingMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ResumableSteps _steps;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantOnboardingMigrations"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager used to update content part definitions.</param>
    /// <param name="steps">The resumable upgrade steps.</param>
    public TenantOnboardingMigrations(IContentDefinitionManager contentDefinitionManager, ResumableSteps steps)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _steps = steps;
    }

    /// <summary>
    /// Creates the tenant onboarding content part definition. A new store starts with buyers unable to choose a prefix
    /// or a domain, so the upgrade step that keeps those on for existing stores is skipped.
    /// </summary>
    /// <returns>The migration version after the tenant onboarding definition is created.</returns>
    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync("TenantOnboardingPart", part => part
            .Attachable()
            .WithDisplayName("Tenant Onboarding")
            .WithDescription("Provides the key properties for tenant onboarding subscription.")
        );

        return 3;
    }

    /// <summary>
    /// A store that already sold sites with domains of their own, or prefixes other than the site's name, keeps offering
    /// them now that both default to off.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await _steps.RequestAtActivationAsync(OnboardingSettingsStep.StepName, new Dictionary<string, string> { [OnboardingSettingsStep.BuyerChoices] = bool.TrueString });

        return 2;
    }

    /// <summary>
    /// A store whose completed sites show it sold sites on a prefix of its own address keeps doing so, now that new stores
    /// don't (M10 of the final security review); any other store keeps the setting off and is told how to sell sites.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> UpdateFrom2Async()
    {
        await _steps.RequestAtActivationAsync(OnboardingSettingsStep.StepName);

        return 3;
    }
}
