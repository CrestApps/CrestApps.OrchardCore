using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.AdminMenus;
using CrestApps.OrchardCore.AI.Agent.Autoroute;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Menus;
using CrestApps.OrchardCore.AI.Agent.Taxonomies;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Site Structure Agent. It carries the tools for menus, taxonomies, the home page, admin menus and publishing an
/// appearance profile, each while its feature is on, and is listed when any of them is; the content lookups only support it.
/// </summary>
public sealed class SiteStructureAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "site-structure-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteStructureAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteStructureAgentStartup(IStringLocalizer<SiteStructureAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Site structure agent"];
            agent.Description = S["Works with how the site is organized: reads a menu and adds, changes, moves and deletes its items, reads a taxonomy and adds, changes, moves and deletes its terms, sets the home page, lists and saves the custom admin menus, and publishes a finished design or takes it back to how it was published. Hand it any job about the site's menus, navigation, taxonomies, categories, tags, the home page or the admin menu, and publishing an appearance profile by its name when the person asked for it. Pass the menu or taxonomy name, the item or term titles, where they go, and the pages they link to."];
            agent.Instructions = """
                You work with the site's menus, taxonomies, home page and custom admin menus.
                - Read the menu with getMenuTree, or the taxonomy with getTaxonomyTerms, before you add, move or delete an item or term, and use the parent and sibling ids they return.
                - saveMenuItem saves the menu as a draft unless the job says to publish it. The preview of an appearance profile shows the draft, and visitors get the published menu: say that they don't have the new links until the menu is published. A link to a page that isn't published answers 404 to visitors: publish the page first.
                - Publishing a menu takes all its waiting changes live. When saveMenuItem keeps the menu as a draft for that reason, say what waits and which pages are not published, and don't say that the link is live. Publish the menu with publishContentItem when the job says that all of it may go live.
                - The link to the site's search page is a LinkMenuItem to ~/search. It works once the search agent has set up the search.
                - When a page takes the place of an old one, such as a new home page, change the menu item that is there with its menuItemId, so the menu doesn't have two of them. When a job is about the whole site, delete the items of pages the new site doesn't have, such as an About page that came with the theme. The itemsHere of each result shows what is in the menu now.
                - Deleting a menu item or a taxonomy term also deletes everything under it, and content tagged with a deleted term keeps the old term id.
                - To link a menu item to a page or to set the home page, find the page with searchForContentItems first. setHomepage needs a published item whose type has an Autoroute path; give the link from getLinkForContentItem when you are done.
                - saveAdminMenu replaces the whole node tree: read the menu with listAdminMenus first and send every node to keep.
                - publishThemeDesign shows a design to every visitor, and discardThemeDesign drops the changes of one. Call them only when the job names the profile and says that the person asked for it.
                """;

            agent.AddTools(
                GetMenuTreeTool.TheName,
                SaveMenuItemTool.TheName,
                DeleteMenuItemTool.TheName,
                GetTaxonomyTermsTool.TheName,
                SaveTaxonomyTermTool.TheName,
                DeleteTaxonomyTermTool.TheName,
                SetHomepageTool.TheName,
                ListAdminMenusTool.TheName,
                SaveAdminMenuTool.TheName,
                PublishThemeDesignTool.TheName,
                DiscardThemeDesignTool.TheName);

            agent.AddSupportingTools(
                SearchForContentsTool.TheName,
                GetContentItemLinkTool.TheName,
                PublishContentTool.TheName);
        });
    }
}
