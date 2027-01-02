using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.TimeTracker.Approvals.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// Describes the settings of approved time in payroll to CrestApps Recipes, when Payroll is on.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, PayrollConstants.Features.Payroll)]
public sealed class PayrollRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, TimeApprovalSettingsSchema>();
}
