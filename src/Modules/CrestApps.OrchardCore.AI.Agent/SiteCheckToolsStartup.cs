using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;
using CrestApps.OrchardCore.ThemeDesigner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tool that checks the pages of the site's content types with the appearance profile the user previews,
/// when the Theme Designer and Contents features are on.
/// </summary>
[RequireFeatures(ThemeDesignerConstants.Features.ThemeDesigner, OrchardCoreFeatureIds.Contents)]
public sealed class SiteCheckToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteCheckToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteCheckToolsStartup(IStringLocalizer<SiteCheckToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<CheckSitePagesTool>(CheckSitePagesTool.TheName)
            .WithTitle(S["Check site pages"])
            .WithDescription(S["Renders the home page and pages of every content type, drafts included, and lists what is wrong: missing pages, parts the old theme draws, placeholder text, dead links, forms that don't work and empty lists."])
            .WithCategory(S["Theme design"])
            .AsRead()
            .RequirePolicy<DesignThemePolicy>()
            .Selectable();
    }
}
