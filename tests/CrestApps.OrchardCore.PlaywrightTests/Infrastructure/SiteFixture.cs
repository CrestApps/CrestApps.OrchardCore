using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.PlaywrightTests.AI;
using CrestApps.OrchardCore.PlaywrightTests.Banking;
using CrestApps.OrchardCore.PlaywrightTests.FollowUps;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.PlaywrightTests.Marketplace;
using CrestApps.OrchardCore.PlaywrightTests.Orders;
using CrestApps.OrchardCore.PlaywrightTests.Shipping;
using CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;
using CrestApps.OrchardCore.Telephony.Extensions;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Themes.Services;

[assembly: AssemblyFixture(typeof(SiteFixture))]

// The journeys share one site on SQLite, which has a single writer, so the classes run one after another. A class whose
// journeys all have tenants of their own can name a collection of its own, which runs beside them.
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// The browser and the site the browser tests drive, shared by the whole run.
/// </summary>
/// <remarks>
/// <para>The site is hosted by the run (<see cref="OrchardTestHost"/>): its Default tenant is set up from the Blank
/// recipe with the administrator in <see cref="TestSiteLogin"/> and the features in <see cref="Features"/>. A journey
/// that needs a feature adds it there (and services no feature registers to <see cref="TenantServices"/>), or sets up a
/// tenant of its own with <see cref="Host"/>. Set
/// <see cref="SiteUrlVariable"/> to drive a running site instead, signed in to with <see cref="UserNameVariable"/> and
/// <see cref="PasswordVariable"/> (by default the local test login).</para>
/// <para>When there is no browser every test is skipped with the reason, unless
/// <see cref="BrowserPool.RequiredVariable"/> is <c>true</c> (CI sets it).</para>
/// </remarks>
public sealed class SiteFixture : IAsyncLifetime
{
    /// <summary>
    /// The environment variable that names a running site to test instead of the hosted one.
    /// </summary>
    public const string SiteUrlVariable = "CRESTAPPS_SITE_URL";

    /// <summary>
    /// The environment variable that holds the administrator user name of the site <see cref="SiteUrlVariable"/> names.
    /// </summary>
    public const string UserNameVariable = "CRESTAPPS_SITE_USERNAME";

    /// <summary>
    /// The environment variable that holds the administrator password of the site <see cref="SiteUrlVariable"/> names.
    /// </summary>
    public const string PasswordVariable = "CRESTAPPS_SITE_PASSWORD";

    /// <summary>
    /// The features the hosted site's Default tenant gets on top of the Blank recipe.
    /// </summary>
    public static readonly string[] Features =
    [
        "CrestApps.OrchardCore.PaymentAuthorizations",
        "CrestApps.OrchardCore.BusinessHours",
        "CrestApps.OrchardCore.FollowUps",
        "CrestApps.OrchardCore.Signatures",
        "CrestApps.OrchardCore.Waivers.SigningLinks",
        "CrestApps.OrchardCore.AI.A2A",
        "CrestApps.OrchardCore.AI.Mcp",
        "CrestApps.OrchardCore.AI.Mcp.Resources.Ftp",
        "CrestApps.OrchardCore.AI.Mcp.Resources.Sftp",
        "CrestApps.OrchardCore.Approvals",
        "CrestApps.OrchardCore.KnowledgeBase.Lifecycle",
        "CrestApps.OrchardCore.AgenticCommerce",
        SiteTheme,
    ];

    /// <summary>
    /// The services every tenant of the hosted site gets on top of its features: what a journey through a building block
    /// needs that only a module using the block would register, such as a kind of follow-up.
    /// </summary>
    public static readonly Action<IServiceCollection>[] TenantServices =
    [
        services => services.AddJourneyFollowUps(),
        services => services.AddAchFileTransport<JourneyBankConnection>(),
        services => services.AddTelephonyProvider<TestPhoneProvider>(TestPhoneProvider.ProviderName),
        services => services.AddJourneyAIModel(),
        services => services.AddJourneyShipping(),
        services => services.AddJourneyVendorPayouts(),
        services => services.AddInterruptedCheckouts(),
        services => services.AddJourneyProviders(),
    ];

    // The Blank recipe sets no site theme, and a public page has no layout without one.
    private const string SiteTheme = "CrestApps.OrchardCore.CrestAppsTheme";

    private BrowserPool _browsers;

    /// <summary>
    /// Gets the host the site runs on, or <see langword="null"/> when the tests drive a running site.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <summary>
    /// Gets the address of the site.
    /// </summary>
    public Uri SiteUrl { get; private set; }

    /// <summary>
    /// Gets the administrator user name of the site.
    /// </summary>
    public string UserName { get; private set; }

    /// <summary>
    /// Gets the administrator password of the site.
    /// </summary>
    public string Password { get; private set; }

    /// <summary>
    /// Gets why the tests are skipped, or <see langword="null"/> when they run.
    /// </summary>
    public string SkipReason => _browsers?.SkipReason;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _browsers = await BrowserPool.StartAsync();

        if (!_browsers.IsAvailable)
        {
            return;
        }

        if (Environment.GetEnvironmentVariable(SiteUrlVariable) is { Length: > 0 } siteUrl)
        {
            SiteUrl = new Uri(siteUrl.EndsWith('/') ? siteUrl : siteUrl + "/");
            UserName = Environment.GetEnvironmentVariable(UserNameVariable) is { Length: > 0 } userName ? userName : TestSiteLogin.UserName;
            Password = Environment.GetEnvironmentVariable(PasswordVariable) is { Length: > 0 } password ? password : TestSiteLogin.Password;

            return;
        }

        Host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SiteFixture).Assembly,
            Name = "playwright",

            // A background task that fires mid-journey would change what the page shows; a journey that needs one runs it.
            RunBackgroundTasks = false,

            // Not UTC, so a time shown without conversion is wrong here as on any user's site, and a "UTC" label is never right.
            SiteTimeZone = "America/Los_Angeles",
            ConfigureOrchard = builder => builder.ConfigureServices(services =>
            {
                foreach (var addServices in TenantServices)
                {
                    addServices(services);
                }
            }),
        });

        await Host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, Features);
        await Host.InTenantAsync(ShellSettings.DefaultShellName, services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "PlaywrightSiteTheme",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Themes",
                ["Site"] = SiteTheme,
            }),
        }));

        SiteUrl = Host.BaseAddress;
        UserName = TestSiteLogin.UserName;
        Password = TestSiteLogin.Password;
    }

    /// <summary>
    /// Opens a page of the site at a viewport, signed in as the administrator when asked. Skips the calling test when
    /// there is no browser.
    /// </summary>
    /// <param name="viewport">The viewport.</param>
    /// <param name="signedIn">Whether to sign in as the administrator first.</param>
    /// <returns>The page.</returns>
    public async Task<SitePage> OpenAsync(Viewport viewport, bool signedIn = true)
    {
        if (SkipReason is not null)
        {
            Assert.Skip(SkipReason);
        }

        var page = await SitePage.OpenAsync(_browsers.Next(), SiteUrl, viewport);

        if (signedIn)
        {
            await page.SignInAsync(UserName, Password);
        }

        return page;
    }

    /// <summary>
    /// Opens a page of another site at a viewport, such as one a journey hosts itself because it needs its own host
    /// configuration. Skips the calling test when there is no browser.
    /// </summary>
    /// <param name="address">The address of the site.</param>
    /// <param name="viewport">The viewport.</param>
    /// <returns>The page, not signed in.</returns>
    public async Task<SitePage> OpenAsync(Uri address, Viewport viewport)
    {
        if (SkipReason is not null)
        {
            Assert.Skip(SkipReason);
        }

        return await SitePage.OpenAsync(_browsers.Next(), address, viewport);
    }

    /// <summary>
    /// Shows the hosted site in another theme until the result is disposed, which brings back the theme it had: the
    /// journeys share the site, so one that leaves its theme behind changes what the next one sees.
    /// </summary>
    /// <param name="themeId">The theme, whose feature is enabled.</param>
    /// <returns>What brings the site's own theme back.</returns>
    public async Task<IAsyncDisposable> UseThemeAsync(string themeId)
    {
        var previous = await Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<ISiteThemeService>().GetSiteThemeNameAsync());

        await SetThemeAsync(themeId);

        return new ThemeInUse(this, previous);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_browsers is not null)
        {
            await _browsers.DisposeAsync();
        }

        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }

    private Task SetThemeAsync(string themeId)
        => Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<ISiteThemeService>().SetSiteThemeAsync(themeId));

    private sealed class ThemeInUse : IAsyncDisposable
    {
        private readonly SiteFixture _site;
        private readonly string _previous;

        public ThemeInUse(SiteFixture site, string previous)
        {
            _site = site;
            _previous = previous;
        }

        public async ValueTask DisposeAsync()
            => await _site.SetThemeAsync(_previous);
    }
}
