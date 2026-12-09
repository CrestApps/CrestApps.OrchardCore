using CrestApps.Core.AI;
using CrestApps.OrchardCore.Staff.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Staff;

/// <summary>
/// Registers <c>setStaffPay</c> while the Staff Compensation and AI features are on. It changes pay as the Pay card does,
/// behind the same permission and password confirmation, and asks for approval before it runs.
/// </summary>
[Feature(StaffConstants.Features.Compensation)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class CompensationAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CompensationAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CompensationAIToolsStartup(IStringLocalizer<CompensationAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetStaffPayTool>(SetStaffPayTool.TheName)
            .WithTitle(S["Set Staff Pay"])
            .WithDescription(S["Sets a staff member's pay as the Pay card does: Hourly or Salary, hourly rates (optionally per kind of work) and yearly salaries from a first day, the loaded hourly cost and the commission percent. Needs Manage staff pay rates and a recently confirmed password; a person changes their own pay only when the site allows it."])
            .WithCategory(S["Staff"])
            .AsWrite()
            .RequireApproval()
            .Selectable();
    }
}

/// <summary>
/// Registers <c>getStaffOrgChart</c> while the Staff Organization Chart and AI features are on.
/// </summary>
[Feature(StaffConstants.Features.OrgChart)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class OrgChartAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrgChartAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OrgChartAIToolsStartup(IStringLocalizer<OrgChartAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetStaffOrgChartTool>(GetStaffOrgChartTool.TheName)
            .WithTitle(S["Get Staff Org Chart"])
            .WithDescription(S["Returns the reporting tree of everyone who works today, or of one team and the teams under it, as the organization chart draws it."])
            .WithCategory(S["Staff"])
            .Selectable();
    }
}
