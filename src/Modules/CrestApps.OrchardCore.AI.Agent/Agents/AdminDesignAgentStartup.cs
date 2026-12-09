using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.AdminSchemes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Admin Design Agent while The Admin Theme is on. It turns a logo or a palette into an admin color scheme
/// people can pick, and only changes the default everyone sees when asked.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.TheAdmin)]
public sealed class AdminDesignAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "admin-design-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdminDesignAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AdminDesignAgentStartup(IStringLocalizer<AdminDesignAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Admin Design Agent"];
            agent.Description = S["Works with how the admin looks: lists the admin color schemes, adds a scheme from a logo's or a brand's colors, changes a scheme's colors, fonts, text size, corners and spacing, makes a scheme the default everyone sees, turns on the theme menu people pick a scheme from, and lists, moves and resizes the admin dashboard's widgets. Hand it any job about the admin dashboard's layout, the admin's colors, color scheme, theme colors, branding colors or matching the admin to a logo. It can't see uploaded files: when the person uploads a logo, read its colors with the image tool first and pass them as #rrggbb. Pass the scheme name too, and whether the person asked to change the default for everyone."];
            agent.Instructions = """
                You work with the admin's color schemes.
                - Call listAdminSchemes first to see the schemes and which one is the default.
                - To match a logo or a brand, add a new scheme with saveAdminScheme, named after the brand. Map the colors: primary is the brand's main color, used for buttons and links, so pick one that reads well with white text; accent is a bright second color; ink is the darkest color (often the logo's background); deep is a dark shade between ink and primary for headings and the top of the menu. Use lightMenu false for a dark logo and true for a light one.
                - Don't change the default scheme unless the person clearly asks to change it for everyone; a new scheme is only an option. People pick it from the theme menu in the top bar, which shows when the admin setting DisplayThemeToggler is on: check it with getSiteSettings (group admin) and turn it on with updateSiteSettings only when the job asks for it.
                - Never change the built-in schemes (Gray, Blue, Ocean, Forest, Plum, Sunset, Graphite) to match a logo; add a new one.
                - Report the scheme's name and four colors, whether it is the default, and the link to the Schemes page.
                - To rearrange the admin dashboard, list its widgets with arrangeAdminDashboardWidgets (no widgets), then send only the widgets to move or resize.
                """;

            agent.AddTools(
                ListAdminSchemesTool.TheName,
                SaveAdminSchemeTool.TheName,
                SetDefaultAdminSchemeTool.TheName,
                ArrangeAdminDashboardWidgetsTool.TheName);

            agent.AddSupportingTools(
                "listSiteSettingsGroups",
                "getSiteSettings",
                "updateSiteSettings");
        });
    }
}
