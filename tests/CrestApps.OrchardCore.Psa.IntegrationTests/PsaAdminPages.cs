using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Asks for admin pages of a tenant as its administrator, to prove they render.
/// </summary>
internal static class PsaAdminPages
{
    /// <summary>
    /// Signs in as the tenant's administrator with a cookie made as the site makes it, and asks for an admin page.
    /// The tenant must not require two-factor sign-in (set it up from the Blank recipe).
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="path">The path after the tenant's prefix, such as <c>Admin/ai/suggestions</c>.</param>
    /// <returns>The status code of the answer.</returns>
    public static async Task<HttpStatusCode> GetAsync(PsaTestHost host, PsaTenant tenant, string path)
    {
        var settings = host.GetSettings(tenant.Name);
        var cookies = await host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(PsaTestHost.AdminUserName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
            var now = DateTimeOffset.UtcNow;
            var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = now.AddHours(1) }, IdentityConstants.ApplicationScheme));
            var context = new DefaultHttpContext();

            options.CookieManager.AppendResponseCookie(context, options.Cookie.Name, value, new CookieOptions());

            return context.Response.Headers.SetCookie.Select(header => header.Split(';', 2)[0]).ToList();
        });

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = host.BaseAddress };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{settings.RequestUrlPrefix}/{path}");

        request.Headers.Add("Cookie", string.Join("; ", cookies));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }
}
