using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// Lets coverage rules name a time window: inside or outside a Business Hours schedule's open hours.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.BusinessHours.BusinessHoursConstants.Features.BusinessHours)]
public sealed class BusinessHoursStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IAgreementTimeWindow, BusinessHoursTimeWindow>();
}
