using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Subscriptions.Migrations;

/// <summary>
/// Adds the content definition metadata for tenant onboarding subscriptions, and keeps the onboarding settings of a store
/// that already sold sites.
/// </summary>
internal sealed class TenantOnboardingMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ResumableSteps _steps;
    private readonly ISiteService _siteService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantOnboardingMigrations"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager used to update content part definitions.</param>
    /// <param name="steps">The resumable upgrade steps.</param>
    /// <param name="siteService">The site service, which holds the onboarding settings.</param>
    /// <param name="logger">The logger settings that can't be read are logged to.</param>
    public TenantOnboardingMigrations(
        IContentDefinitionManager contentDefinitionManager,
        ResumableSteps steps,
        ISiteService siteService,
        ILogger<TenantOnboardingMigrations> logger)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _steps = steps;
        _siteService = siteService;
        _logger = logger;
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
        // The next version, which always follows, starts the step.
        await _steps.RequestAsync(OnboardingSettingsStep.StepName, new Dictionary<string, string> { [OnboardingSettingsStep.BuyerChoices] = bool.TrueString });

        return 2;
    }

    /// <summary>
    /// A store whose completed sites show it sold sites on a prefix of its own address keeps doing so, now that new stores
    /// don't (M10 of the final security review); any other store keeps the setting off and is told how to sell sites.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> UpdateFrom2Async()
    {
        // A query that fails here fails the migration, as any other does: it takes the session all of them share with it.
        var site = await _siteService.GetSiteSettingsAsync();
        var data = new Dictionary<string, string>();

        try
        {
            // The settings are kept with the request, so a first run that fails doesn't lose what the upgrade began with.
            data[OnboardingSettingsStep.SettingsKey] = OnboardingSettingsStep.Describe(site.GetOrCreate<SubscriptionOnboardingSettings>());
        }
        catch (Exception exception)
        {
            // Stored settings that make no sense must not undo every migration of this start.
            data[OnboardingSettingsStep.SettingsKey] = OnboardingSettingsStep.Unreadable;
            _logger.LogWarning(exception, "The tenant onboarding settings could not be read, so the upgrade leaves them as they are.");
        }

        // Always: until the step has decided, the store refuses what it sold before.
        await _steps.RequestAtActivationAsync(OnboardingSettingsStep.StepName, data, always: true);

        return 3;
    }
}
