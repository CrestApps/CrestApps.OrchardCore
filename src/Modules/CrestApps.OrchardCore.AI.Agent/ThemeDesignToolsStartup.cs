using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.ThemeDesigner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the theme design tools, which design the front-end and admin themes in the signed-in user's theme draft,
/// when the Theme Designer feature is on.
/// </summary>
[RequireFeatures(ThemeDesignerFeatures.ThemeDesigner)]
public sealed class ThemeDesignToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeDesignToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemeDesignToolsStartup(IStringLocalizer<ThemeDesignToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        AddProfileTools(services);
        AddTemplateTools(services);
        AddResourceTools(services);
        AddPageTools(services);
    }

    private void AddProfileTools(IServiceCollection services)
    {
        services.AddCoreAITool<GetThemeDesignOverviewTool>(GetThemeDesignOverviewTool.TheName)
            .WithTitle(S["Get theme design overview"])
            .WithDescription(S["Returns the active themes, what the user may change, the appearance profiles and how templates and site resources work."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<CreateThemeProfileTool>(CreateThemeProfileTool.TheName)
            .WithTitle(S["Create profile"])
            .WithDescription(S["Creates an appearance profile, empty or as a copy of another one, and works on it."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<ListStarterDesignsTool>(ListStarterDesignsTool.TheName)
            .WithTitle(S["List starter designs"])
            .WithDescription(S["Lists the ready-made designs of a whole site, the colors, fonts and texts each takes, and the content the home page can show."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<ApplyStarterDesignTool>(ApplyStarterDesignTool.TheName)
            .WithTitle(S["Apply starter design"])
            .WithDescription(S["Makes the templates and the stylesheet of an appearance profile from a ready-made design, with the site's colors, fonts, texts and content."])
            .WithCategory(S["Theme design"])

            // It adds templates, as saving one does. The values are data, but a person decides about a new look once.
            .AsSecurity()
            .RequirePolicy<ApplyStarterDesignPolicy>()
            .Selectable();

        services.AddCoreAITool<SelectThemeProfileTool>(SelectThemeProfileTool.TheName)
            .WithTitle(S["Work on profile"])
            .WithDescription(S["Makes an appearance profile the one the other tools change, and previews it."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<RevertThemeDesignChangeTool>(RevertThemeDesignChangeTool.TheName)
            .WithTitle(S["Undo profile change"])
            .WithDescription(S["Takes one item of the profile the user works on back to how it was last published."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<SetThemeDesignPreviewTool>(SetThemeDesignPreviewTool.TheName)
            .WithTitle(S["Preview profile"])
            .WithDescription(S["Turns on or off whether the user sees the profile they work on while browsing."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<PublishThemeDesignTool>(PublishThemeDesignTool.TheName)
            .WithTitle(S["Publish profile"])
            .WithDescription(S["Publishes an appearance profile as a whole: everyone sees the site with it."])
            .WithCategory(S["Theme design"])
            .AsSecurity()
            .RequirePolicy<DesignThemePolicy>()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<DiscardThemeDesignTool>(DiscardThemeDesignTool.TheName)
            .WithTitle(S["Discard profile changes"])
            .WithDescription(S["Takes a profile back to how it was last published, or deletes it when it never was."])
            .WithCategory(S["Theme design"])
            .AsDestructive()
            .RequirePolicy<DesignThemePolicy>()
            .RequireApproval()
            .Selectable();
    }

    private void AddTemplateTools(IServiceCollection services)
    {
        services.AddCoreAITool<ListThemeShapesTool>(ListThemeShapesTool.TheName)
            .WithTitle(S["List theme shapes"])
            .WithDescription(S["Lists the shapes the active front-end or admin theme renders, which templates can replace."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<GetThemeShapeSourceTool>(GetThemeShapeSourceTool.TheName)
            .WithTitle(S["Get theme shape source"])
            .WithDescription(S["Reads the template the active theme renders a shape with."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<ListShapeTemplatesTool>(ListShapeTemplatesTool.TheName)
            .WithTitle(S["List shape templates"])
            .WithDescription(S["Lists the front-end or admin templates of the profile the user works on and of the site."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<GetShapeTemplateTool>(GetShapeTemplateTool.TheName)
            .WithTitle(S["Get shape template"])
            .WithDescription(S["Reads a template as the profile the user works on and the site have it."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<SaveShapeTemplateTool>(SaveShapeTemplateTool.TheName)
            .WithTitle(S["Save shape template"])
            .WithDescription(S["Adds or changes a Liquid template in the profile the user works on, after checking it parses."])
            .WithCategory(S["Theme design"])

            // The designer's own pages render the profile, so a template is code that runs as them: a person approves it.
            .AsSecurity()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();

        services.AddCoreAITool<RemoveShapeTemplateTool>(RemoveShapeTemplateTool.TheName)
            .WithTitle(S["Remove shape template"])
            .WithDescription(S["Takes a template out of the profile the user works on."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePolicy<ManageThemeTemplatesPolicy>()
            .Selectable();
    }

    private void AddResourceTools(IServiceCollection services)
    {
        services.AddCoreAITool<ListSiteResourcesTool>(ListSiteResourcesTool.TheName)
            .WithTitle(S["List site resources"])
            .WithDescription(S["Lists the stylesheets and scripts of the profile the user works on and of the site."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePermission(SiteResourcesPermissions.ManageSiteResources)
            .Selectable();

        services.AddCoreAITool<GetSiteResourceTool>(GetSiteResourceTool.TheName)
            .WithTitle(S["Get site resource"])
            .WithDescription(S["Reads a stylesheet or script as the profile the user works on and the site have it."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePermission(SiteResourcesPermissions.ManageSiteResources)
            .Selectable();

        services.AddCoreAITool<SaveSiteResourceTool>(SaveSiteResourceTool.TheName)
            .WithTitle(S["Save site resource"])
            .WithDescription(S["Adds or changes a stylesheet or script in the profile the user works on, minified."])
            .WithCategory(S["Theme design"])

            // A script in the profile runs in the designer's browser, on the admin too: a person approves it.
            .AsSecurity()
            .RequirePermission(SiteResourcesPermissions.ManageSiteResources)
            .Selectable();

        services.AddCoreAITool<RemoveSiteResourceTool>(RemoveSiteResourceTool.TheName)
            .WithTitle(S["Remove site resource"])
            .WithDescription(S["Takes a stylesheet or script out of the profile the user works on."])
            .WithCategory(S["Theme design"])
            .AsWrite()
            .RequirePermission(SiteResourcesPermissions.ManageSiteResources)
            .Selectable();
    }

    private void AddPageTools(IServiceCollection services)
    {
        services.AddCoreAITool<PreviewThemePageTool>(PreviewThemePageTool.TheName)
            .WithTitle(S["Preview page with profile"])
            .WithDescription(S["Renders a page as the user sees it, with the profile they preview: status, errors, stylesheets, scripts, and markup that shows which template drew each part."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();

        services.AddCoreAITool<FindPageTemplatesTool>(FindPageTemplatesTool.TheName)
            .WithTitle(S["Find page templates"])
            .WithDescription(S["Finds which templates drew a part of a page, by its text or markup, with the name a template must take to replace each."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();
    }
}
