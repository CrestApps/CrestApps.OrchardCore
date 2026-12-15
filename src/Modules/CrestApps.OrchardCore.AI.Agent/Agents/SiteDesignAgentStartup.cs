using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Shortcodes;
using CrestApps.OrchardCore.AI.Agent.SiteDesign;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Site Design Agent with the AI Agent feature (issue 1412, O6): themes, Liquid templates of the site and the
/// admin, placements, shortcode templates and which shapes render a content item. Each tool joins when its feature is on.
/// </summary>
public sealed class SiteDesignAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "site-design-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteDesignAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteDesignAgentStartup(IStringLocalizer<SiteDesignAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Site Design Agent"];
            agent.Description = S["Works with how the site looks: lists the themes and sets the site or admin theme, lists, reads, creates and changes Liquid templates of the site and the admin, lists and changes placement rules, creates and changes shortcode templates, and shows which shapes and templates render a content item. It does not delete templates, placements or shortcode templates, or copy a theme's template (a person does that on the admin pages). Hand it any job about themes, templates, how content is laid out or shortcodes. Pass the theme, template or shape names and the Liquid or rules the user gave."];
            agent.Instructions = """
                You work with the site's themes, templates, placements and shortcode templates.
                - Find the theme with listThemes; setTheme needs an enabled theme and changes what every visitor or admin user sees at once.
                - Before you write a template, find the shape name Orchard Core looks for with listShapeAlternates (by content type) or inspectContentItemShapes (for one item, with which template renders each shape). Read an existing template with getTemplate first; saveTemplate replaces its Liquid and it goes live at once.
                - Read the rules with listPlacements before savePlacement: the rules you send replace all the rules of that shape type.
                - listShortcodes lists the shortcodes editors can use; saveShortcodeTemplate creates or changes a Liquid one.
                """;

            agent.AddTools(
                ListThemesTool.TheName,
                SetThemeTool.TheName,
                ListTemplatesTool.TheName,
                GetTemplateTool.TheName,
                SaveTemplateTool.TheName,
                InspectContentItemShapesTool.TheName,
                ListPlacementsTool.TheName,
                SavePlacementTool.TheName,
                SaveShortcodeTemplateTool.TheName);

            agent.AddSupportingTools(
                ListShapeAlternatesTool.TheName,
                ListShortcodesTool.TheName,
                "searchForContentItems");
        });
    }
}
