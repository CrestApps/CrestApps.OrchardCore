using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Commerce.IntegrationTests;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Theming;
using MimeKit;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// A store in a parent tenant that sells sites, with the CrestApps Theme.
/// </summary>
public class SellerStoreFixture : IAsyncLifetime
{
    private readonly SiteFixture _site;

    public SellerStoreFixture(SiteFixture site)
        : this(site, new ParentStoreFixture())
    {
    }

    protected SellerStoreFixture(SiteFixture site, ParentStoreFixture store)
    {
        _site = site;
        Store = store;
    }

    /// <summary>
    /// Gets the store.
    /// </summary>
    public ParentStoreFixture Store { get; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        if (_site.SkipReason is not null)
        {
            return;
        }

        await Store.InitializeAsync();
        await DressStoreAsync();
    }

    /// <summary>
    /// Gives the store its theme and its name.
    /// </summary>
    protected virtual async Task DressStoreAsync()
    {
        await Store.Host.EnableFeaturesAsync(ParentStoreFixture.Store, ThemingConstants.CrestAppsThemeId, "OrchardCore.Contents", "OrchardCore.ContentTypes");
        await Store.Host.RunRecipeAsync(ParentStoreFixture.Store, new JsonObject
        {
            ["name"] = "SellerStore",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Themes", ["Site"] = ThemingConstants.CrestAppsThemeId },
                new JsonObject { ["name"] = "Settings", ["SiteName"] = "Site Seller" }),
        });
    }

    /// <summary>
    /// Opens the store as a new customer, or as its administrator.
    /// </summary>
    /// <param name="viewportName">The name of the viewport.</param>
    /// <param name="isCustomer">Whether to sign a new customer in.</param>
    /// <param name="customerName">The name of that customer, for one who signs in again.</param>
    public async Task<SitePage> OpenAsync(string viewportName, bool isCustomer, string customerName = null)
    {
        // The shared fixture skips before the address is read when the tests are skipped.
        var page = await _site.OpenAsync(Store.Address ?? _site.SiteUrl, Viewport.Named(viewportName));
        var name = TestSiteLogin.UserName;

        if (isCustomer)
        {
            name = customerName ?? "buyer" + Guid.NewGuid().ToString("N")[..8];
            await Store.InStoreAsync(services => OrchardTestHost.CreateUserAsync(services, name));
        }

        await page.SignInAsync(name, TestSiteLogin.Password);

        return page;
    }

    /// <summary>
    /// Opens the store as somebody who isn't signed in.
    /// </summary>
    /// <param name="viewportName">The name of the viewport.</param>
    public Task<SitePage> OpenAsVisitorAsync(string viewportName)
        => _site.OpenAsync(Store.Address ?? _site.SiteUrl, Viewport.Named(viewportName));

    /// <summary>
    /// Opens an address of a site that was sold.
    /// </summary>
    /// <param name="url">The address.</param>
    /// <param name="viewportName">The name of the viewport.</param>
    public async Task<SitePage> OpenSiteAsync(string url, string viewportName)
    {
        var address = new UriBuilder(url) { Port = Store.Host.BaseAddress.Port }.Uri;
        var page = await _site.OpenAsync(new Uri(address.GetLeftPart(UriPartial.Authority) + "/"), Viewport.Named(viewportName));
        await page.GotoAsync(address.PathAndQuery.TrimStart('/'));

        return page;
    }

    /// <summary>
    /// Returns the text of the e-mails sent to an address.
    /// </summary>
    /// <param name="email">The address.</param>
    public IReadOnlyList<string> GetEmails(string email)
    {
        var outbox = Path.Combine(Store.Host.ContentRootPath, "Sites", ParentStoreFixture.Store, "Emails", "outbox");

        return !Directory.Exists(outbox)
            ? []
            : [.. Directory.EnumerateFiles(outbox, "*.eml")
                .Select(file => MimeMessage.Load(file, TestContext.Current.CancellationToken))
                .Where(message => message.To.Mailboxes.Any(mailbox => mailbox.Address == email))
                .Select(message => message.TextBody)];
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Store.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
