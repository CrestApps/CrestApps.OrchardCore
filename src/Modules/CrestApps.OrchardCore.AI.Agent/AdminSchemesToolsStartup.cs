using CrestApps.Core.AI;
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
            .WithTitle(S["List Admin Color Schemes"])
            .WithDescription(S["Lists the admin color schemes with their four colors (primary, deep, ink, accent), which one is the default everyone sees, and which ones the admin theme added."])
            .WithCategory(S["Design"])
            .Selectable();

        // Adding a scheme only adds an option, and the tool refuses to change the default scheme, so it doesn't ask.
        services.AddCoreAITool<SaveAdminSchemeTool>(SaveAdminSchemeTool.TheName)
            .WithTitle(S["Save Admin Color Scheme"])
            .WithDescription(S["Adds an admin color scheme, or changes one that isn't the default, from four #rrggbb colors (primary, deep, ink, accent), with optional fonts, text size, corners and spacing. A new scheme is only an option people can pick from the theme menu; it doesn't change what everyone sees."])
            .WithCategory(S["Design"])
            .AsWrite()
            .Selectable();

        // Everyone who hasn't picked their own scheme sees the new default at once, so it asks first.
        services.AddCoreAITool<SetDefaultAdminSchemeTool>(SetDefaultAdminSchemeTool.TheName)
            .WithTitle(S["Set Default Admin Color Scheme"])
            .WithDescription(S["Makes an admin color scheme the default one, so everyone who hasn't picked their own scheme sees the admin in its colors. Use it only when the person asks to change the default for everyone."])
            .WithCategory(S["Design"])
            .AsWrite()
            .RequireApproval()
            .Selectable();
    }
}

/// <summary>
/// Registers the tool that lists, moves and resizes the admin dashboard's widgets when the Admin Dashboard feature is
/// on (issue 1412, O6).
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AdminDashboard)]
public sealed class AdminDashboardToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdminDashboardToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AdminDashboardToolsStartup(IStringLocalizer<AdminDashboardToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ArrangeAdminDashboardWidgetsTool>(ArrangeAdminDashboardWidgetsTool.TheName)
            .WithTitle(S["Arrange Admin Dashboard Widgets"])
            .WithDescription(S["Lists the admin dashboard's widgets with their position and size, or moves and resizes them."])
            .WithCategory(S["Admin"])
            .AsWrite()
            .Selectable();
    }
}
