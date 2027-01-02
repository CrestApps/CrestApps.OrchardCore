using System.Net;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Models;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A store in a parent tenant sells sites that are its child tenants, from the sign-up button to the end of the subscription.
/// </summary>
public sealed partial class SitesOfAParentStoreTests : IClassFixture<ParentStoreFixture>
{
    private readonly ParentStoreFixture _store;

    public SitesOfAParentStoreTests(ParentStoreFixture store)
    {
        _store = store;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ABoughtSite_IsAChildTenantWithAnInvitedAdministrator_AndFollowsItsSubscription()
    {
        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var address = NewAddress();

        // Act
        var bought = await _store.BuySiteAsync(customer, address);
        await _store.RunProvisioningAsync();

        // Assert
        var job = await _store.FindJobAsync(bought.ItemId);
        var child = await _store.FindChildAsync(job);

        Assert.Equal((TenantProvisioningStatus.Succeeded, 1, null), (job.Status, job.AttemptCount, job.LastError));
        Assert.NotNull(child);
        Assert.Equal(child.Entry.TenantName, job.TenantName);
        Assert.Equal(child.Address, job.SiteUrl);
        Assert.StartsWith($"http://{address}.", job.SiteUrl, StringComparison.Ordinal);
        Assert.Equal("Riverside Training", child.Entry.DisplayName);
        Assert.Equal("Subscription:" + job.SubscriptionId, child.Entry.Owner.ToString());
        Assert.Equal("sold-site", child.Entry.Plan.FeatureProfile);
        Assert.Equal(ChildTenantRuntimeState.Running, child.State);
        Assert.Equal(1, _store.CountEmails(address + "@example.com"));
        Assert.Null(job.ProtectedAdminPassword);

        var mySites = await customer.GetStringAsync("Admin/my-sites", Token);
        Assert.Contains(">Ready<", mySites, StringComparison.Ordinal);
        Assert.Contains($"href=\"{job.SiteUrl}", mySites, StringComparison.Ordinal);
        Assert.Contains("Riverside Training", mySites, StringComparison.Ordinal);
        Assert.DoesNotContain(job.TenantName, mySites, StringComparison.Ordinal);

        // Act: the subscription is suspended, resumed and ended.
        await ChangeAsync(job, service => service.PauseAsync(job.SubscriptionId, "Test", Token));
        var suspended = await _store.FindChildAsync(job);
        await ChangeAsync(job, service => service.ResumeAsync(job.SubscriptionId, Token));
        var resumed = await _store.FindChildAsync(job);
        await ChangeAsync(job, service => service.ExpireAsync(job.SubscriptionId, "Test", Token));
        var ended = await _store.FindChildAsync(job);

        // Assert
        Assert.Equal(ChildTenantRuntimeState.Suspended, suspended.State);
        Assert.True(suspended.Suspension.CanBeLiftedByAutomation);
        Assert.Equal(ChildTenantRuntimeState.Running, resumed.State);
        Assert.Equal(ChildTenantRuntimeState.Suspended, ended.State);
        Assert.Equal(TenantState.Disabled, _store.Host.GetSettings(job.TenantName).State);
    }

    [Fact]
    public async Task ASiteBoughtWithPayLater_IsCreatedOnceItIsPaid()
    {
        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var address = NewAddress();
        var bought = await _store.BuySiteAsync(customer, address, payLater: true);

        // Act
        await _store.RunProvisioningAsync();
        var unpaid = await _store.FindJobAsync(bought.ItemId);
        var sitesBefore = await CountSitesAsync(address);
        await SoldSiteStore.PayUnnoticedAsync(_store.Host, bought, ParentStoreFixture.Store);
        await _store.InStoreAsync(async services =>
        {
            var job = await services.GetRequiredService<ITenantProvisioningJobStore>().FindByIdAsync(bought.ItemId, Token);

            return await services.GetRequiredService<TenantProvisioningPaymentRelease>().ReleaseByStaffAsync(job, Token);
        });
        await _store.RunProvisioningAsync();

        // Assert
        Assert.Equal((TenantProvisioningStatus.AwaitingPayment, 0), (unpaid.Status, sitesBefore));
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await _store.FindJobAsync(bought.ItemId)).Status);
        Assert.Equal(1, await CountSitesAsync(address));
    }

    [Fact]
    public async Task ASiteAPersonSuspended_StaysSuspended_WhenItsSubscriptionIsPaid()
    {
        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer, NewAddress());
        await _store.RunProvisioningAsync();
        var job = await _store.FindJobAsync(bought.ItemId);
        var child = await _store.FindChildAsync(job);
        var suspended = await _store.InStoreAsync(services => services.GetRequiredService<IChildTenantProvisioner>()
            .EnsureSuspendedAsync(new ChildTenantTarget(child.Entry.EntryId, default), new HierarchyActor("staff", "Staff"), "Reported content", Token));
        Assert.True(suspended.Succeeded, suspended.GetError());
        Assert.False((await _store.FindChildAsync(job)).Suspension.CanBeLiftedByAutomation);

        // Act
        await ChangeAsync(job, service => service.PauseAsync(job.SubscriptionId, "Test", Token));
        await ChangeAsync(job, service => service.ResumeAsync(job.SubscriptionId, Token));

        // Assert
        Assert.Equal(ChildTenantRuntimeState.Suspended, (await _store.FindChildAsync(job)).State);
    }

    [Fact]
    public async Task TenBuyersOfOneAddress_GiveOneSiteAndNineRefusals_AndOnlyOneIsCharged()
    {
        // Arrange: each of them passed the new-site step while the address was free.
        var address = NewAddress();
        var checkouts = new List<(HttpClient Customer, string CheckoutId)>();

        for (var i = 0; i < 10; i++)
        {
            var customer = await _store.CreateCustomerAsync();
            checkouts.Add((customer, await ParentStoreFixture.ChooseSiteAsync(customer, address)));
        }

        // Act
        var answers = await Task.WhenAll(checkouts.Select(async checkout => (checkout.Customer, checkout.CheckoutId, Answer: await ParentStoreFixture.BeginPaymentAsync(checkout.Customer, checkout.CheckoutId))));

        // Assert
        var winner = Assert.Single(answers, answer => answer.Answer.Status == HttpStatusCode.OK);
        Assert.All(answers.Where(answer => answer.CheckoutId != winner.CheckoutId), answer => Assert.Contains("choose another one. You weren", answer.Answer.Body, StringComparison.Ordinal));

        var bought = await _store.FinishAsync(winner.Customer, winner.CheckoutId);
        await _store.RunProvisioningAsync();

        Assert.Equal(TenantProvisioningStatus.Succeeded, (await _store.FindJobAsync(bought.ItemId)).Status);
        Assert.Equal(1, await CountSitesAsync(address));

        foreach (var (customer, _) in checkouts)
        {
            customer.Dispose();
        }
    }

    [Fact]
    public async Task AStoreWithoutMail_CreatesTheSiteOnce_AndInvitesItsAdministratorLater()
    {
        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var address = NewAddress();
        var bought = await _store.BuySiteAsync(customer, address);

        try
        {
            await _store.SetMailAsync(isOn: false);

            // Act
            await _store.RunProvisioningAsync();
            var waiting = await _store.FindJobAsync(bought.ItemId);

            // Assert
            Assert.NotEqual(TenantProvisioningStatus.Succeeded, waiting.Status);
            Assert.Contains("administrator could not be invited", waiting.LastError, StringComparison.Ordinal);
            Assert.Equal(1, await CountSitesAsync(address));
        }
        finally
        {
            await _store.SetMailAsync(isOn: true);
        }

        // Act
        await MakeDueAsync(bought.ItemId);
        await _store.RunProvisioningAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await _store.FindJobAsync(bought.ItemId)).Status);
        Assert.Equal(1, await CountSitesAsync(address));
        Assert.Equal(1, _store.CountEmails(address + "@example.com"));
    }

    /// <summary>
    /// The process can stop after the site was made and before the job said so.
    /// </summary>
    [Fact]
    public async Task ASiteThatWasCreatedButNotRecorded_IsRecordedByTheNextAttempt()
    {
        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var address = NewAddress();
        var bought = await _store.BuySiteAsync(customer, address);
        await _store.RunProvisioningAsync();
        var site = (await _store.FindChildAsync(bought)).Entry.TenantName;
        await _store.InStoreAsync(async services =>
        {
            var jobs = services.GetRequiredService<ITenantProvisioningJobStore>();
            var job = await jobs.FindByIdAsync(bought.ItemId, Token);

            job.Status = TenantProvisioningStatus.Running;
            job.TenantName = address;
            job.CompletedUtc = null;
            job.SiteUrl = null;
            job.NextAttemptUtc = null;
            await jobs.UpdateAsync(job, Token);

            return job;
        });

        // Act
        await _store.RunProvisioningAsync();

        // Assert
        var recorded = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal((TenantProvisioningStatus.Succeeded, site, null), (recorded.Status, recorded.TenantName, recorded.LastError));
        Assert.Equal(1, await CountSitesAsync(address));
        Assert.Equal(1, _store.CountEmails(address + "@example.com"));
    }

    private static string NewAddress()
        => "site" + Guid.NewGuid().ToString("N")[..8];

    private Task<object> ChangeAsync(TenantProvisioningJob job, Func<ISubscriptionLifecycleService, Task> change)
        => _store.InStoreAsync<object>(async services =>
        {
            await change(services.GetRequiredService<ISubscriptionLifecycleService>());

            return job;
        });

    private Task<TenantProvisioningJob> MakeDueAsync(string jobId)
        => _store.InStoreAsync(async services =>
        {
            var jobs = services.GetRequiredService<ITenantProvisioningJobStore>();
            var job = await jobs.FindByIdAsync(jobId, Token);

            job.NextAttemptUtc = null;
            await jobs.UpdateAsync(job, Token);

            return job;
        });

    // The child tenants with an address that starts with this label, whatever they are named.
    private Task<int> CountSitesAsync(string address)
        => Task.FromResult(_store.Host.ShellHost.GetAllSettings().Count(settings => settings.RequestUrlHost?.StartsWith(address + ".", StringComparison.OrdinalIgnoreCase) == true));
}
