using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Checkout.AI;

/// <summary>
/// Builds a discount link, which the <c>discount/{code}</c> page of the storefront opens: it keeps the code for the
/// buyer's next checkout and sends them on to a page of the site.
/// </summary>
internal static class StoreDiscountLinks
{
    /// <summary>
    /// Builds the discount link of a code, absolute when there is a request to build it from.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="code">The code.</param>
    /// <param name="redirect">The page of the site to go on to, such as <c>/products</c>, or <see langword="null"/> for the
    /// home page.</param>
    /// <returns>The link.</returns>
    public static string Build(IServiceProvider services, string code, string redirect = null)
    {
        var request = services.GetService<IHttpContextAccessor>()?.HttpContext?.Request;
        var path = $"/discount/{Uri.EscapeDataString(code)}";

        if (!string.IsNullOrEmpty(redirect))
        {
            path += "?redirect=" + Uri.EscapeDataString(redirect);
        }

        return request is null || !request.Host.HasValue
            ? path
            : $"{request.Scheme}://{request.Host}{request.PathBase}{path}";
    }
}
