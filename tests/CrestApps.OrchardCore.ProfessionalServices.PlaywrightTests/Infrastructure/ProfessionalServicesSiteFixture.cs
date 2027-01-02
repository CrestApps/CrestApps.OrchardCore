using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

[assembly: AssemblyFixture(typeof(ProfessionalServicesSiteFixture))]

// The workflows share one site on SQLite, which has a single writer: two classes writing at once could each wait on the
// other (one holding the write transaction, the other a number series lock) until the 10-second series lock timed out,
// which failed whichever test lost. All the classes are one collection, so they run one after another.
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;

/// <summary>
/// The browser and the site the professional services end-to-end tests drive, shared by the whole run.
/// </summary>
/// <remarks>
/// <para>The browser is Playwright's Chromium (<see cref="BrowserPool"/>). When it can't be installed or started (no
/// network, no browser dependencies), every test is skipped with the reason, so the project passes on a machine without a
/// browser. Set <see cref="BrowserPool.RequiredVariable"/> to <c>true</c> (CI does) to fail instead.</para>
/// <para>The site is a running one when <see cref="SiteUrlVariable"/> names it, signed in to with
/// <see cref="UserNameVariable"/> and <see cref="PasswordVariable"/> (by default those of
/// <see cref="TestSiteLogin"/>). Otherwise the fixture hosts one itself (<see cref="ProfessionalServicesTestHost"/>): an Orchard Core host on
/// a loopback port whose Default tenant is set up from the Professional Services recipe with the features the tests need.</para>
/// </remarks>
public sealed class ProfessionalServicesSiteFixture : IAsyncLifetime
{
    /// <summary>
    /// The environment variable that names a running site to test instead of the hosted one.
    /// </summary>
    public const string SiteUrlVariable = "PROFESSIONAL_SERVICES_SITE_URL";

    /// <summary>
    /// The environment variable that holds the administrator user name of the site <see cref="SiteUrlVariable"/> names.
    /// </summary>
    public const string UserNameVariable = "PROFESSIONAL_SERVICES_ADMIN_USERNAME";

    /// <summary>
    /// The environment variable that holds the administrator password of the site <see cref="SiteUrlVariable"/> names.
    /// </summary>
    public const string PasswordVariable = "PROFESSIONAL_SERVICES_ADMIN_PASSWORD";

    // The features the hosted site's Default tenant gets on top of the Professional Services recipe's.
    private static readonly string[] _features =
    [
        TicketsConstants.Features.Tickets,

        // E-mail to tickets (brings the e-mail messaging channel along).
        CrestApps.OrchardCore.Tickets.Email.TicketsEmailConstants.Feature,

        // Agreements billed on invoices.
        AgreementInvoicingConstants.Features.Area,

        // Service operations: templates, recurring tickets, the knowledge base lifecycle and the client portal.
        TicketsConstants.Features.Templates,
        TicketsConstants.Features.Recurring,
        global::CrestApps.OrchardCore.KnowledgeBase.Lifecycle.KnowledgeLifecycleConstants.Feature,
        global::CrestApps.OrchardCore.ProfessionalServices.Portal.ProfessionalServicesPortalConstants.Feature,

        // The ticket reports, such as Ticket Service Level Attainment.
        global::CrestApps.OrchardCore.Reports.ReportsConstants.Feature,

        // The role dashboards, report widgets on Orchard Core's admin dashboard.
        global::CrestApps.OrchardCore.Reports.ReportWidgetConstants.AdminDashboardFeature,

        // Time approval and posting.
        CrestApps.OrchardCore.TimeTracker.TimeTrackerConstants.Features.Approvals,

        // Assets as configuration items, tickets on assets and change management.
        CrestApps.OrchardCore.Assets.AssetsConstants.Features.Relationships,
        CrestApps.OrchardCore.Assets.AssetsConstants.Features.Software,
        TicketsCmdbConstants.Features.Changes,

        // Quotes.
        CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Estimates,

        // Projects, their templates and milestone billing.
        CrestApps.OrchardCore.Projects.ProjectsConstants.Features.Projects,
        CrestApps.OrchardCore.Projects.ProjectsConstants.Features.Templates,
        CrestApps.OrchardCore.Projects.ProjectsConstants.Features.Billing,

        // The projects of the client portal.
        CrestApps.OrchardCore.Projects.ProjectsConstants.Features.Portal,

        // The projects API and the project.* webhooks.
        CrestApps.OrchardCore.Projects.ProjectsConstants.Features.Api,
        CrestApps.OrchardCore.Webhooks.WebhooksConstants.Feature.Webhooks,

        // Procurement without the store: suppliers, requisitions, purchase orders, serial numbers and assets.
        CrestApps.OrchardCore.Inventory.Core.InventoryConstants.Features.Inventory,
        CrestApps.OrchardCore.Inventory.Core.InventoryConstants.Features.PurchaseOrders,
        CrestApps.OrchardCore.Inventory.Core.InventoryConstants.Features.Requisitions,
        CrestApps.OrchardCore.Inventory.Core.InventoryConstants.Features.Tracking,

        // Resource planning (brings Workforce along).
        CrestApps.OrchardCore.ResourcePlanning.ResourcePlanningConstants.Features.ResourcePlanning,

        // Billing review and expenses.
        CrestApps.OrchardCore.Expenses.ExpensesConstants.Features.Expenses,
        CrestApps.OrchardCore.Expenses.ExpensesConstants.Features.Billing,

        // Accounting sync. The package features (QuickBooks Online, Xero) stay off: they need real credentials.
        CrestApps.OrchardCore.AccountingSync.AccountingSyncConstants.Features.AccountingSync,

        // RMM connectors. AI Suggestions stays off: it needs an AI deployment the site does not configure.
        CrestApps.OrchardCore.Integrations.Rmm.RmmConstants.Features.Rmm,
        CrestApps.OrchardCore.Integrations.Rmm.RmmConstants.Features.NinjaOne,

        // The access review data source for evidence exports.
        CrestApps.OrchardCore.Users.UsersConstants.Feature.AccessReview,

        // The professional services KPIs, their reports and the nightly snapshots.
        global::CrestApps.OrchardCore.ProfessionalServices.Analytics.ProfessionalServicesAnalyticsConstants.Feature,

        // Work orders made from tickets, dispatched to technicians and billed through Invoicing.
        CrestApps.OrchardCore.WorkOrders.WorkOrdersConstants.Features.WorkOrders,
        CrestApps.OrchardCore.Dispatch.DispatchConstants.Features.Dispatch,

        // Dispatch books technicians inside their published shifts.
        CrestApps.OrchardCore.Workforce.WorkforceConstants.Features.ShiftPlanning,

        // A quote's product section becomes an order (brings the store's carts and checkout along).
        global::CrestApps.OrchardCore.Orders.Core.OrderConstants.Features.Orders,
    ];

    private BrowserPool _browsers;
    private ProfessionalServicesTestHost _host;

    /// <summary>
    /// Gets the host the fixture runs the site on, or <see langword="null"/> when it tests a running site
    /// (<see cref="SiteUrlVariable"/>), whose setup the tests cannot reach.
    /// </summary>
    public ProfessionalServicesTestHost Host => _host;

    /// <summary>
    /// Gets the hosted site's Default tenant, or <see langword="null"/> when it tests a running site.
    /// </summary>
    public TestTenant Tenant { get; private set; }

    /// <summary>
    /// Gets the shared browser, or <see langword="null"/> when the tests are skipped.
    /// </summary>
    public IBrowser Browser => _browsers is { IsAvailable: true } ? _browsers.Next() : null;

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

        var siteUrl = Environment.GetEnvironmentVariable(SiteUrlVariable);

        if (!string.IsNullOrWhiteSpace(siteUrl))
        {
            SiteUrl = new Uri(siteUrl.EndsWith('/') ? siteUrl : siteUrl + "/");
            UserName = Environment.GetEnvironmentVariable(UserNameVariable) is { Length: > 0 } userName ? userName : TestSiteLogin.UserName;
            Password = Environment.GetEnvironmentVariable(PasswordVariable) is { Length: > 0 } password ? password : TestSiteLogin.Password;

            return;
        }

        _host = new ProfessionalServicesTestHost();
        await _host.InitializeAsync();
        Tenant = await _host.SetupTenantAsync(ShellSettings.DefaultShellName, _features);

        // The browser tests exercise pages, not the session policy (SessionPolicyTests in the integration tests cover it),
        // so the hosted site turns it off before any browser reaches it and its idle and absolute limits never sign a run
        // out. The administrator the tests sign in as is not asked for a second factor.
        await _host.InTenantAsync(Tenant, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            var sessionPolicy = (await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == UsersConstants.Feature.SessionPolicy).ToList();

            if (sessionPolicy.Count > 0)
            {
                await features.DisableFeaturesAsync(sessionPolicy, force: true);
            }
        });

        SiteUrl = _host.BaseAddress;
        UserName = TestSiteLogin.UserName;
        Password = TestSiteLogin.Password;
    }

    /// <summary>
    /// Gets whether the site is hosted by the run, so a test can run code inside it (<see cref="InSiteAsync{T}"/>).
    /// </summary>
    public bool IsHosted => _host is not null;

    /// <summary>
    /// Runs code inside the hosted site's Default tenant, as a background job of it would, such as moving a timer's
    /// warning point into the past instead of waiting for it.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <returns>The operation's result.</returns>
    public Task<T> InSiteAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host is null ? throw new InvalidOperationException("The site isn't hosted by the run.") : _host.InTenantAsync(Tenant, operation);

    /// <summary>
    /// Opens a page of the site at a viewport, signed in as the administrator when asked. Skips the calling test when
    /// there is no browser.
    /// </summary>
    /// <param name="viewport">The viewport, or <see langword="null"/> for a desktop.</param>
    /// <param name="signedIn">Whether to sign in as the administrator first.</param>
    /// <returns>The page.</returns>
    public async Task<SitePage> OpenAsync(Viewport viewport = null, bool signedIn = true)
    {
        SkipWhenUnavailable();

        var page = await SitePage.OpenAsync(_browsers.Next(), SiteUrl, viewport);

        if (signedIn)
        {
            await page.SignInAsync(UserName, Password);
        }

        return page;
    }

    /// <summary>
    /// Skips the calling test when there is no browser.
    /// </summary>
    public void SkipWhenUnavailable()
    {
        if (SkipReason is not null)
        {
            Assert.Skip(SkipReason);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_browsers is not null)
        {
            await _browsers.DisposeAsync();
        }

        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}
