using CrestApps.Core.AI.Claude;
using CrestApps.Core.AI.Claude.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.OrchardCore.AI.Chat.Claude.Drivers;
using CrestApps.OrchardCore.AI.Chat.Claude.Services;
using CrestApps.OrchardCore.AI.Chat.Claude.Settings;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Chat.Claude;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public Startup(IStringLocalizer<Startup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAIClaudeOrchestrator();
        services.ConfigureOptions<ClaudeOptionsConfiguration>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOrchestratorAvailabilityProvider, ClaudeOrchestratorAvailabilityProvider>());

        services.AddDisplayDriver<AIProfile, AIProfileClaudeDisplayDriver>();
        services.AddDisplayDriver<AIProfileTemplate, AIProfileTemplateClaudeDisplayDriver>();
        services.AddDisplayDriver<ChatInteraction, ChatInteractionClaudeDisplayDriver>();

        services
            .AddSiteDisplayDriver<ClaudeSettingsDisplayDriver>()
            .AddNavigationProvider<AISiteSettingsAdminMenu>();
        services.AddSiteSettingsPermission(AIConstants.AISettingsGroupId, ClaudePermissionProvider.ManageClaudeSettings);

        services.AddPermissionProvider<ClaudePermissionProvider>();

        // The key is sent to the address of these settings, so a recipe that changes it doesn't take the secret along.
        services.AddSettingsSecretRecipeEvents<ClaudeSettings, ClaudeSecretSettings>(
            settings => string.IsNullOrWhiteSpace(settings.BaseUrl) ? ClaudeSettingsDisplayDriver.DefaultBaseUrl : settings.BaseUrl,
            secrets =>
            {
                var hadName = !string.IsNullOrWhiteSpace(secrets.ApiKeySecretName);
                secrets.ApiKeySecretName = null;

                return hadName;
            });
    }
}
