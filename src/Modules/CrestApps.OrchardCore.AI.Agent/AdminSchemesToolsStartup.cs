using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.AdminSchemes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tools that list, add and change the admin color schemes and pick the default one, when The Admin Theme
/// is on. The schemes are read through the theme's export step, so the Deployment feature is needed too. They need
/// <c>ApplyTheme</c>, as the Schemes page does.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.TheAdmin, OrchardCoreFeatureIds.Deployment)]
public sealed class AdminSchemesToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdminSchemesToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AdminSchemesToolsStartup(IStringLocalizer<AdminSchemesToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListAdminSchemesTool>(ListAdminSchemesTool.TheName)
            .WithTitle(S["List admin color schemes"])
            .WithDescription(S["Lists the admin color schemes with their four colors (primary, deep, ink, accent), which one is the default everyone sees, and which ones the admin theme added."])
            .WithCategory(S["Design"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ApplyTheme)
            .Selectable();

        // Adding a scheme only adds an option, and the tool refuses to change the default scheme, so it doesn't ask.
        services.AddCoreAITool<SaveAdminSchemeTool>(SaveAdminSchemeTool.TheName)
            .WithTitle(S["Save admin color scheme"])
            .WithDescription(S["Adds an admin color scheme, or changes one that isn't the default, from four #rrggbb colors (primary, deep, ink, accent), with optional fonts, text size, corners and spacing. A new scheme is only an option people can pick from the theme menu; it doesn't change what everyone sees."])
            .WithCategory(S["Design"])
            .AsWrite()
            .RequirePermission(OrchardCorePermissions.ApplyTheme)
            .Selectable();

        // Everyone who hasn't picked their own scheme sees the new default at once, so it asks first.
        services.AddCoreAITool<SetDefaultAdminSchemeTool>(SetDefaultAdminSchemeTool.TheName)
            .WithTitle(S["Set default admin color scheme"])
            .WithDescription(S["Makes an admin color scheme the default one, so everyone who hasn't picked their own scheme sees the admin in its colors. Use it only when the person asks to change the default for everyone."])
            .WithCategory(S["Design"])
            .AsWrite()
            .RequireApproval()
            .RequirePermission(OrchardCorePermissions.ApplyTheme)
            .Selectable();
    }
}
