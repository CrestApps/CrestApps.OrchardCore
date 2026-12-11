using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.BackgroundTasks;
using CrestApps.OrchardCore.AI.Agent.Communications;
using CrestApps.OrchardCore.AI.Agent.DataLocalization;
using CrestApps.OrchardCore.AI.Agent.Features;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.AI.Agent.System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Site Configuration Agent while the Features feature is on. The tools for site settings, translations,
/// background tasks and test email and SMS messages join when their features are on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Features)]
public sealed class SiteConfigurationAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "site-configuration-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteConfigurationAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteConfigurationAgentStartup(IStringLocalizer<SiteConfigurationAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Site Configuration Agent"];
            agent.Description = S["Works with the site's setup and its background tasks: reads and changes site settings and custom settings groups, finds, enables and disables features (on this tenant, or on another one from the default tenant), lists and saves translations of the site's dynamic strings and shows how much of each culture is translated, lists the time zones, lists background tasks and runs one now, and sends a test email or text message to check the email and SMS settings. Hand it any job about site settings, custom settings, features or modules, translations of the site's strings, time zones, background tasks, or checking email and SMS. Pass the setting, feature or task names, the culture, and the values the user gave."];
            agent.Instructions = """
                You work with the site's settings, features, translations and background tasks.
                - Find the settings group with listSiteSettingsGroups and read it with getSiteSettings before updateSiteSettings. Send only the fields to change, in the shape getSiteSettings returned.
                - Find a feature's exact id with searchSiteFeature or getSiteFeature before you enable or disable it.
                - Custom settings groups (content types with the CustomSettings stereotype) are read with getCustomSettings and changed with saveCustomSettings, sending only the parts and fields to change.
                - See what is missing for a culture with getTranslationStatistics or listDynamicTranslations before saveDynamicTranslations; strings you don't send keep their translation.
                - listTimeZones gives the IANA ids a setting or a user's time zone takes.
                - runBackgroundTask only queues the task. Check the result afterwards with listBackgroundTasks.
                - Each message from sendTestSms costs money, so send one only when the job asks for it.
                """;

            agent.AddTools(
                ListSiteSettingsGroupsTool.TheName,
                GetSiteSettingsTool.TheName,
                UpdateSiteSettingsTool.TheName,
                ListFeaturesTool.TheName,
                FeaturesSearchTool.TheName,
                GetFeatureTool.TheName,
                EnableFeatureTool.TheName,
                DisableFeatureTool.TheName,
                ListDynamicTranslationsTool.TheName,
                SaveDynamicTranslationsTool.TheName,
                ListBackgroundTasksTool.TheName,
                RunBackgroundTaskTool.TheName,
                SendTestEmailTool.TheName,
                SendTestSmsTool.TheName,
                GetCustomSettingsTool.TheName,
                SaveCustomSettingsTool.TheName,
                GetTranslationStatisticsTool.TheName,
                "listTimeZoneMaps",
                ListTimeZoneTool.TheName);
        });
    }
}
