using System.Globalization;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Guards;

/// <summary>
/// Answers a request for the address of a hierarchy tenant that doesn't run, such as a suspended, removed or unfinished
/// child tenant, with a page of the host. It runs ahead of every tenant, and in the Default tenant too, which would
/// answer such a request itself before the tenants were loaded.
/// </summary>
internal sealed class UnavailableAddressMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IShellHost _shellHost;
    private readonly IRunningShellTable _runningShells;
    private readonly TenantHierarchyOptions _options;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnavailableAddressMiddleware"/> class.
    /// </summary>
    /// <param name="next">The next middleware.</param>
    /// <param name="shellHost">The shell host, to read the tenant list.</param>
    /// <param name="runningShells">Finds the tenant that answers a request.</param>
    /// <param name="options">The options, for the scheme of the addresses.</param>
    /// <param name="environment">The environment.</param>
    /// <param name="logger">The logger.</param>
    public UnavailableAddressMiddleware(
        RequestDelegate next,
        IShellHost shellHost,
        IRunningShellTable runningShells,
        IOptions<TenantHierarchyOptions> options,
        IWebHostEnvironment environment,
        ILogger<UnavailableAddressMiddleware> logger)
    {
        _next = next;
        _shellHost = shellHost;
        _runningShells = runningShells;
        _options = options.Value;
        _environment = environment;
        _logger = logger;
    }

    /// <summary>
    /// Handles the request.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        if (Find(context.Request) is not { } site)
        {
            await _next(context);

            return;
        }

        var response = context.Response;
        response.StatusCode = site.State == UnavailableSiteState.NotFound ? StatusCodes.Status404NotFound : StatusCodes.Status503ServiceUnavailable;
        response.ContentType = "text/html; charset=utf-8";
        response.Headers.CacheControl = "no-store";
        response.Headers["X-Robots-Tag"] = "noindex";

        if (GetRetryAfterSeconds(site.State) is { } seconds)
        {
            response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        await response.WriteAsync(await RenderAsync(context, site), context.RequestAborted);
    }

    private UnavailableSite Find(HttpRequest request)
    {
        // Whoever needs the tenants loads them. A check that only asks whether the process lives must not wait for that.
        if (_shellHost is not GuardedShellHost { IsInitialized: true })
        {
            return null;
        }

        // An address a running tenant claims is that tenant's. One that is not set up yet would show its setup page.
        return _runningShells.Match(request.Host, request.Path, fallbackToDefault: false) is { } claimed && (claimed.IsRunning() || !claimed.IsInTenantHierarchy())
            ? null
            : UnavailableAddressRules.Find(request.Host.Value, _shellHost.GetAllSettings(), TenantHierarchyUrls.GetScheme(_options, _environment, request));
    }

    private static int? GetRetryAfterSeconds(UnavailableSiteState state)
        => state switch
        {
            UnavailableSiteState.BeingCreated => UnavailableSitePage.CreationRefreshSeconds,
            UnavailableSiteState.Maintenance => 300,
            UnavailableSiteState.Suspended => 3600,
            _ => null,
        };

    // The Default tenant always runs, so its translations and its languages are used.
    private async Task<string> RenderAsync(HttpContext context, UnavailableSite site)
    {
        string html = null;

        try
        {
            await (await _shellHost.GetScopeAsync(_shellHost.GetSettings(ShellSettings.DefaultShellName))).UsingServiceScopeAsync(async scope =>
            {
                var localization = scope.ServiceProvider.GetRequiredService<ILocalizationService>();
                var culture = ChooseCulture(context.Request, await localization.GetSupportedCulturesAsync()) ?? await localization.GetDefaultCultureAsync();

                using (CultureScope.Create(culture ?? string.Empty))
                {
                    html = UnavailableSitePage.Render(site, scope.ServiceProvider.GetRequiredService<IStringLocalizer<UnavailableAddressMiddleware>>());
                }
            });
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The page of a site that is not available is shown without its translation, because the Default tenant did not answer.");
        }

        return html ?? UnavailableSitePage.Render(site, NullStringLocalizer.Instance);
    }

    internal static string ChooseCulture(HttpRequest request, string[] supported)
    {
        if (supported is null || supported.Length == 0)
        {
            return null;
        }

        var wanted = request.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(language => language.Quality ?? 1)
            .Select(language => language.Value.Value);

        foreach (var name in wanted)
        {
            // "fr-CA" is served in "fr", and "fr" in the first French the site has.
            var match = supported.FirstOrDefault(culture => string.Equals(culture, name, StringComparison.OrdinalIgnoreCase)) ??
                supported.FirstOrDefault(culture => name.StartsWith(culture + "-", StringComparison.OrdinalIgnoreCase) && culture.Length > 0) ??
                supported.FirstOrDefault(culture => culture.StartsWith(name.Split('-')[0] + "-", StringComparison.OrdinalIgnoreCase));

            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }
}
