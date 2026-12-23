using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Workforce.ContactCenter.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.ContactCenter;

/// <summary>
/// Describes the Time Tracker stages of agent states to CrestApps Recipes.
/// </summary>
[Feature(WorkforceContactCenterConstants.Features.TimeTracker)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class ContactCenterTimeTrackerRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, ContactCenterTimeStagesSchema>();
    }
}
