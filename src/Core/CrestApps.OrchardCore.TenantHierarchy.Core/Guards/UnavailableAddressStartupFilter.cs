using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Guards;

/// <summary>
/// Puts <see cref="UnavailableAddressMiddleware"/> ahead of Orchard Core, which answers an address no running tenant
/// claims with an empty "not found", or sends it to the Default tenant.
/// </summary>
internal sealed class UnavailableAddressStartupFilter : IStartupFilter
{
    /// <inheritdoc/>
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.UseMiddleware<UnavailableAddressMiddleware>();
            next(app);
        };
}
