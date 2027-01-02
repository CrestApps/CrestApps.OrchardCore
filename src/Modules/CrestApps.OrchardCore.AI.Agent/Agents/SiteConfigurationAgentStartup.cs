using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.BackgroundTasks;
using CrestApps.OrchardCore.AI.Agent.Communications;
using CrestApps.OrchardCore.AI.Agent.DataLocalization;
using CrestApps.OrchardCore.AI.Agent.Features;
using CrestApps.OrchardCore.AI.Agent.Settings;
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
            agent.DisplayText = S["Site configuration agent"];
            agent.Description = S["Works with the site's setup and its background tasks: reads and changes site settings, finds, enables and disables features, lists and saves translations of the site's dynamic strings, lists background tasks and runs one now, and sends a test email or text message to check the email and SMS settings. Hand it any job about site settings, features or modules, translations of the site's strings, background tasks, or checking email and SMS. Pass the setting, feature or task names, the culture, and the values the user gave."];
            agent.Instructions = """
                You work with the site's settings, features, translations and background tasks.
                - Find the settings group with listSiteSettingsGroups and read it with getSiteSettings before updateSiteSettings. Send only the fields to change, in the shape getSiteSettings returned.
                - Find a feature's exact id with searchSiteFeature or getSiteFeature before you enable or disable it.
                - Know which feature gives a site what it needs, and turn on only what is missing: pages with addresses OrchardCore.Title and OrchardCore.Autoroute; text OrchardCore.Html; fields OrchardCore.ContentFields; widgets on a page OrchardCore.Flows and OrchardCore.Widgets; lists of items, such as events OrchardCore.Lists; menus OrchardCore.Menu; the home page OrchardCore.HomeRoute; images OrchardCore.Media; forms OrchardCore.Forms with OrchardCore.Workflows.Http; e-mail OrchardCore.Email with a provider, such as OrchardCore.Email.Smtp, that the person sets up; categories OrchardCore.Taxonomies; a search page for visitors OrchardCore.Search with OrchardCore.Lucene, which the search agent then sets up; being found by search engines OrchardCore.Seo and OrchardCore.Sitemaps; the design CrestApps.OrchardCore.ThemeDesigner.
                - Turn on all the features of a job together and before other work, and name the ones you turned on. Their tools are there once the chat has asked the person about the next change, and from the person's next message at the latest.
                - See what is missing for a culture with listDynamicTranslations before saveDynamicTranslations; strings you don't send keep their translation.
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
                SendTestSmsTool.TheName);
        });
    }
}
