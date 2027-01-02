using System.Net;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The headers and cookie flags a professional services tenant sends (ASVS V3, security README "Platform"). The Professional Services recipe turns on
/// Orchard Core's Security feature with a frame-ancestors, base-uri and object-src policy, nosniff and no-referrer; the
/// sign-in and antiforgery cookies are HTTP-only and same-site. HSTS, HTTPS redirection and the Secure flag over HTTPS
/// are hosting configuration: this host serves plain HTTP.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class SecurityHeadersTests
{
    private readonly ProfessionalServicesTestHost _host;

    public SecurityHeadersTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task TheProfessionalServicesTenant_SendsTheSecurityHeaders_OnTheSignInPageAndThePortal()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var loginPath = await _host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IOptions<global::OrchardCore.Users.UserOptions>>().Value.LoginPath));

        // Act
        using var signIn = await GetAsync(tenant, loginPath);
        using var portal = await GetAsync(tenant, string.Empty);

        // Assert
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);

        foreach (var response in new[] { signIn, portal })
        {
            Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
            Assert.Equal("no-referrer", Header(response, "Referrer-Policy"));

            var policy = Header(response, "Content-Security-Policy");
            Assert.Contains("frame-ancestors 'self'", policy, StringComparison.Ordinal);
            Assert.Contains("base-uri 'self'", policy, StringComparison.Ordinal);
            Assert.Contains("object-src 'none'", policy, StringComparison.Ordinal);
        }

        // A page with a form also says it may only be framed by the site, for browsers without frame-ancestors.
        Assert.Equal("SAMEORIGIN", Header(signIn, "X-Frame-Options"));
    }

    [Fact]
    public async Task TheProfessionalServicesTenant_SetsHttpOnlySameSiteCookies_SecureOverHttps()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var (loginPath, signInCookie, antiforgeryCookie) = await _host.InTenantAsync(tenant, services => Task.FromResult((
            services.GetRequiredService<IOptions<global::OrchardCore.Users.UserOptions>>().Value.LoginPath,
            services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme).Cookie,
            services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value.Cookie)));

        // Act: the sign-in page writes the antiforgery cookie.
        using var signIn = await GetAsync(tenant, loginPath);
        var antiforgery = signIn.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(value => value.StartsWith(antiforgeryCookie.Name + "=", StringComparison.Ordinal))
            : null;

        // Assert: the sign-in cookie, as the cookie handler writes it.
        Assert.True(signInCookie.HttpOnly);
        Assert.NotEqual(SameSiteMode.None, signInCookie.SameSite);
        Assert.NotEqual(CookieSecurePolicy.None, signInCookie.SecurePolicy);

        // The antiforgery cookie, as sent.
        Assert.NotNull(antiforgery);
        Assert.Contains("httponly", antiforgery, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", antiforgery, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(CookieSecurePolicy.None, antiforgeryCookie.SecurePolicy);
    }

    private async Task<HttpResponseMessage> GetAsync(TestTenant tenant, string path)
    {
        var settings = _host.GetSettings(tenant.Name);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress };

        return await client.GetAsync($"{settings.RequestUrlPrefix}/{path.TrimStart('/')}", TestContext.Current.CancellationToken);
    }

    private static string Header(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? string.Join(", ", values) : null;
}
