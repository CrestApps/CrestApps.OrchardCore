using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Agent.SiteDesign;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the theme tools when Themes and Deployment are on (issue 1412, O6). Themes are read and set through
/// Orchard Core's Themes deployment and recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Themes, OrchardCoreFeatureIds.Deployment)]
public sealed class ThemesToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemesToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemesToolsStartup(IStringLocalizer<ThemesToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListThemesTool>(ListThemesTool.TheName)
            .WithTitle(S["List Themes"])
            .WithDescription(S["Lists the site and admin themes with which are enabled and which are the current site and admin theme."])
            .WithCategory(S["Site Design"])
            .Selectable();

        services.AddCoreAITool<SetThemeTool>(SetThemeTool.TheName)
            .WithTitle(S["Set Theme"])
            .WithDescription(S["Makes an enabled theme the current site or admin theme. Every visitor, or every admin user, sees it at once."])
            .WithCategory(S["Site Design"])
            .AsWrite()
            .RequireApproval()
            .Selectable();
    }
}

/// <summary>
/// Registers the template tools when Templates and Deployment are on (issue 1412, O6). Site and admin templates are
/// read and saved through Orchard Core's Templates and AdminTemplates deployment and recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Templates, OrchardCoreFeatureIds.Deployment)]
public sealed class TemplatesToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TemplatesToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TemplatesToolsStartup(IStringLocalizer<TemplatesToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListTemplatesTool>(ListTemplatesTool.TheName)
            .WithTitle(S["List Templates"])
            .WithDescription(S["Lists the Liquid template overrides of the site or the admin, by shape name, with their descriptions."])
            .WithCategory(S["Site Design"])
            .Selectable();

        services.AddCoreAITool<GetTemplateTool>(GetTemplateTool.TheName)
            .WithTitle(S["Get Template"])
            .WithDescription(S["Reads one Liquid template override of the site or the admin: its content and description."])
            .WithCategory(S["Site Design"])
            .Selectable();

        services.AddCoreAITool<SaveTemplateTool>(SaveTemplateTool.TheName)
            .WithTitle(S["Save Template"])
            .WithDescription(S["Creates or changes a Liquid template override of the site or the admin; it goes live at once. Liquid that doesn't parse is refused."])
            .WithCategory(S["Site Design"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<InspectContentItemShapesTool>(InspectContentItemShapesTool.TheName)
            .WithTitle(S["Inspect Content Item Shapes"])
            .WithDescription(S["Lists the shapes a content item renders in a display type, their alternates, and which template override renders each (otherwise the theme's file)."])
            .WithCategory(S["Site Design"])
            .Selectable();
    }
}

/// <summary>
/// Registers the placement tools when Placements and Deployment are on (issue 1412, O6).
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Placements, OrchardCoreFeatureIds.Deployment)]
public sealed class PlacementsToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlacementsToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PlacementsToolsStartup(IStringLocalizer<PlacementsToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListPlacementsTool>(ListPlacementsTool.TheName)
            .WithTitle(S["List Placements"])
            .WithDescription(S["Lists the placement rules by shape type: where each shape goes (zone and position) and the conditions of each rule."])
            .WithCategory(S["Site Design"])
            .Selectable();

        services.AddCoreAITool<SavePlacementTool>(SavePlacementTool.TheName)
            .WithTitle(S["Save Placement"])
            .WithDescription(S["Creates or replaces the placement rules of a shape type: where it goes (zone and position, or hidden) and on which content types, parts, display types or paths. Rules left out are removed."])
            .WithCategory(S["Site Design"])
            .AsWrite()
            .RequireApproval()
            .Selectable();
    }
}

/// <summary>
/// Registers the shortcode template tool when Shortcode Templates and Deployment are on (issue 1412, O6).
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.ShortcodesTemplates, OrchardCoreFeatureIds.Deployment)]
public sealed class ShortcodeTemplatesToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShortcodeTemplatesToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ShortcodeTemplatesToolsStartup(IStringLocalizer<ShortcodeTemplatesToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveShortcodeTemplateTool>(SaveShortcodeTemplateTool.TheName)
            .WithTitle(S["Save Shortcode Template"])
            .WithDescription(S["Creates or changes a Liquid shortcode template: name, content, hint, usage, default value and categories. Values left out are kept."])
            .WithCategory(S["Site Design"])
            .AsWrite()
            .RequireApproval()
            .Selectable();
    }
}
