using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.Api;
using CrestApps.OrchardCore.TimeTracker;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Maps the rates JSON API, <c>api/rates/v1</c>.
/// </summary>
[Feature(RatesConstants.Features.Api)]
public sealed class ApiStartup : StartupBase
{
    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapRatesApi();
}
