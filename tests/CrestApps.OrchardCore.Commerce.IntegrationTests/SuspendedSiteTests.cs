using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using OrchardCore.Environment.Shell;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// What the address of a sold site answers after its subscription was not paid, and how its buyer gets it back.
/// </summary>
public sealed class SuspendedSiteTests : IClassFixture<ParentStoreFixture>
{
    private readonly ParentStoreFixture _store;

    public SuspendedSiteTests(ParentStoreFixture store)
    {
        _store = store;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnUnpaidSite_TellsVisitorsNothing_AndLeadsItsBuyerToPayAndBack()
    {
        // Arrange
        await SetBaseUrlAsync();
        var (customer, job) = await BuyAsync();
        using var _ = customer;
        var customerEmail = await _store.InStoreAsync(async services => (await services.GetRequiredService<ISubscriptionManager>().FindByIdAsync(job.SubscriptionId, Token)) is { } subscription
            ? ((User)await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(subscription.OwnerId)).Email
            : null);

        // Act 1: the renewal fails and the days to pay pass.
        await ChangeAsync(job, service => service.MarkPastDueAsync(job.SubscriptionId, "The card was declined.", Token));
        await ChangeAsync(job, service => service.ExpireAsync(job.SubscriptionId, "Not paid.", Token));

        // Assert 1: a visitor reads no reason.
        using var visitor = await _store.Host.CreateClientAsync(cancellationToken: Token);
        using var page = await visitor.GetAsync(SiteUrl(job), Token);
        var html = await page.Content.ReadAsStringAsync(Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, page.StatusCode);
        Assert.Contains("This site is not available right now", html, StringComparison.Ordinal);
        Assert.All(["paid", "pay", "subscription", "suspend"], word => Assert.DoesNotContain(word, html, StringComparison.OrdinalIgnoreCase));

        // Assert 2: the buyer is told by e-mail, with a link to pay.
        var email = Assert.Single(ReadEmails(), message => message.Subject == "Your site Riverside Training is suspended" && message.To.Mailboxes.Single().Address == customerEmail);
        Assert.Contains("nothing on it is deleted", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("/subscriptions/card/", email.TextBody, StringComparison.Ordinal);

        // Assert 3: their own sites say it too.
        var mySites = await customer.GetStringAsync("Admin/my-sites", Token);
        Assert.Contains(">Suspended<", mySites, StringComparison.Ordinal);
        Assert.Contains("See subscription", mySites, StringComparison.Ordinal);

        // Act 2: the buyer follows the link of the page and pays.
        var ownerPath = OwnerPath(html);
        using var toCard = await customer.GetAsync(ownerPath, Token);
        Assert.Equal(HttpStatusCode.Redirect, toCard.StatusCode);
        var form = TestForm.Read(await customer.GetStringAsync(toCard.Headers.Location, Token), "/subscriptions/card/");
        using var paid = await customer.PostAsync(form.Action, new FormUrlEncodedContent(form.Fields), Token);
        var paidHtml = await paid.Content.ReadAsStringAsync(Token);

        // Assert 4: the site runs again, and the page leads there.
        Assert.Contains("Your payment was received", paidHtml, StringComparison.Ordinal);
        Assert.Contains("Open your site", paidHtml, StringComparison.Ordinal);
        Assert.Contains($"href=\"{job.SiteUrl}", paidHtml, StringComparison.Ordinal);
        Assert.Equal(ChildTenantRuntimeState.Running, (await _store.FindChildAsync(job)).State);
        using var back = await visitor.GetAsync(SiteUrl(job) + "/Login", Token);
        Assert.Equal(HttpStatusCode.OK, back.StatusCode);
        Assert.Contains("is running", await customer.GetStringAsync(ownerPath, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheOwnerPage_ShowsNothingToAnyoneElse()
    {
        // Arrange
        var (customer, job) = await BuyAsync();
        using var _ = customer;
        await ChangeAsync(job, service => service.ExpireAsync(job.SubscriptionId, "Not paid.", Token));
        var path = "site-owner/" + (await _store.FindChildAsync(job)).Entry.EntryId;
        using var stranger = await _store.CreateCustomerAsync();
        using var visitor = await _store.Host.CreateClientAsync(_store.Address, cancellationToken: Token);

        // Act
        using var strangersAnswer = await stranger.GetAsync(path, Token);
        using var unknown = await stranger.GetAsync("site-owner/doesnotexist", Token);
        using var visitorsAnswer = await visitor.GetAsync(path, Token);
        var strangersPage = await strangersAnswer.Content.ReadAsStringAsync(Token);

        // Assert
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (strangersAnswer.StatusCode, unknown.StatusCode));
        Assert.DoesNotContain("Riverside Training", strangersPage, StringComparison.Ordinal);
        Assert.Contains("belong to the account", strangersPage, StringComparison.Ordinal);
        Assert.Contains("/Login", visitorsAnswer.Headers.Location.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ASiteAPersonSuspended_TellsItsBuyerToContactTheStore()
    {
        // Arrange
        var (customer, job) = await BuyAsync();
        using var _ = customer;
        var child = await _store.FindChildAsync(job);
        await _store.InStoreAsync(services => services.GetRequiredService<IChildTenantProvisioner>()
            .EnsureSuspendedAsync(new ChildTenantTarget(child.Entry.EntryId, default), new HierarchyActor("staff", "Staff"), "Reported content", Token));

        // Act
        var page = await customer.GetStringAsync("site-owner/" + child.Entry.EntryId, Token);

        // Assert
        Assert.Contains("Riverside Training is paused", page, StringComparison.Ordinal);
        Assert.Contains("to start it again", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Reported content", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APlatformWithItsOwnHost_StillAnswersForItsHierarchy_AndForNothingElse()
    {
        // Arrange: Orchard Core sends the Default tenant nothing but its own host now.
        var (customer, job) = await BuyAsync();
        using var _ = customer;
        await ChangeAsync(job, service => service.ExpireAsync(job.SubscriptionId, "Not paid.", Token));
        var platform = _store.Host.GetSettings(ShellSettings.DefaultShellName);
        platform.RequestUrlHost = "platform.localhost";
        await _store.Host.ShellHost.UpdateShellSettingsAsync(platform);

        try
        {
            using var visitor = await _store.Host.CreateClientAsync(cancellationToken: Token);

            // Act
            using var suspended = await visitor.GetAsync(SiteUrl(job), Token);
            using var removed = await visitor.GetAsync($"http://neverthere.{ParentStoreFixture.Store}.localhost:{_store.Address.Port}/", Token);
            using var unknown = await visitor.GetAsync($"http://elsewhere.localhost:{_store.Address.Port}/", Token);

            // Assert
            Assert.Equal(HttpStatusCode.ServiceUnavailable, suspended.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, removed.StatusCode);
            Assert.Contains("This site is not available", await removed.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);

            // Orchard Core itself answers an address nobody has with nothing at all.
            Assert.Empty(await unknown.Content.ReadAsStringAsync(Token));
        }
        finally
        {
            platform = _store.Host.GetSettings(ShellSettings.DefaultShellName);
            platform.RequestUrlHost = null;
            await _store.Host.ShellHost.UpdateShellSettingsAsync(platform);
        }
    }

    private static string OwnerPath(string html)
    {
        var start = html.IndexOf("/site-owner/", StringComparison.Ordinal);

        Assert.True(start > 0, html);

        return html[(start + 1)..html.IndexOf('"', start)];
    }

    private string SiteUrl(TenantProvisioningJob job)
        => new UriBuilder(job.SiteUrl) { Port = _store.Address.Port }.Uri.ToString().TrimEnd('/');

    private async Task<(HttpClient Customer, TenantProvisioningJob Job)> BuyAsync()
    {
        var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer, "site" + Guid.NewGuid().ToString("N")[..8]);
        await _store.RunProvisioningAsync();

        return (customer, await _store.FindJobAsync(bought.ItemId));
    }

    private Task<object> ChangeAsync(TenantProvisioningJob job, Func<ISubscriptionLifecycleService, Task> change)
        => _store.InStoreAsync<object>(async services =>
        {
            await change(services.GetRequiredService<ISubscriptionLifecycleService>());

            return job;
        });

    // Links in an e-mail that no request sends are made from the address in the site settings.
    private Task SetBaseUrlAsync()
        => _store.Host.RunRecipeAsync(ParentStoreFixture.Store, new JsonObject
        {
            ["name"] = "BaseUrl",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "Settings", ["BaseUrl"] = _store.Address.ToString() }),
        });

    private List<MimeMessage> ReadEmails()
        => [.. Directory.EnumerateFiles(Path.Combine(_store.Host.ContentRootPath, "Sites", ParentStoreFixture.Store, "Emails", "outbox"), "*.eml").Select(file => MimeMessage.Load(file, Token))];
}
