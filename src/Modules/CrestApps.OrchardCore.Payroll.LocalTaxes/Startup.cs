using CrestApps.OrchardCore.Payroll.LocalTaxes.Drivers;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes;

/// <summary>
/// Registers the page that suggests a person's local tax codes, and its link on their pay profile.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<LocalTaxSuggestionService>();
        services.AddDisplayDriver<EmployeePayProfile, PayProfileLocalTaxesDisplayDriver>();
    }
}
