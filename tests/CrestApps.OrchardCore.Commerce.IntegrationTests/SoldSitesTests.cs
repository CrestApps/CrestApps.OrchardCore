using System.Net;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// Issue 1808: a site bought through the checkout was created and ran, but its job was never recorded as created, so the
/// customer didn't get it and billing couldn't suspend it. These tests buy a site as a customer does, on a real database,
/// and let Orchard Core set it up.
/// </summary>
public sealed class SoldSitesTests : IClassFixture<SoldSitesFixture>
{
    private readonly SoldSitesFixture _store;

    public SoldSitesTests(SoldSitesFixture store)
    {
        _store = store;
    }

    [Fact]
    public async Task ASitePaidFor_IsRecordedOnTheFirstAttempt_AndEndsWithItsSubscription()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer);

        // Act
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert: the job is done, the customer can open the site, and its administrator can sign in to it.
        var job = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal((TenantProvisioningStatus.Succeeded, 1, null), (job.Status, job.AttemptCount, job.LastError));

        var mySites = await customer.GetStringAsync("Admin/my-sites", cancellationToken);

        Assert.Contains(">Ready<", mySites, StringComparison.Ordinal);
        Assert.Contains($"href=\"/{job.Prefix}\"", mySites, StringComparison.Ordinal);

        using var administrator = await _store.Host.CreateClientAsync(new Uri(_store.Host.BaseAddress, job.Prefix + "/"), SoldSitesFixture.SiteAdministrator, cancellationToken: cancellationToken);

        // Act: the subscription ends.
        await AssertLinkedAsync(job);
        await _store.InStoreAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().ExpireAsync(job.SubscriptionId, "Test", cancellationToken));

        // Assert: so does the site.
        Assert.Equal(TenantState.Disabled, _store.Host.GetSettings(job.TenantName).State);
    }

    /// <summary>
    /// The process died after Orchard Core finished the site and before the job was saved.
    /// </summary>
    [Fact]
    public async Task ASiteThatWasCreatedButNotRecorded_IsRecordedByTheNextAttempt()
    {
        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);
        await SoldSiteStore.ForgetSiteAsync(_store.Host, bought);
        var tenantId = _store.Host.GetSettings(bought.TenantName).TenantId;

        // Act
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert
        var job = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal((TenantProvisioningStatus.Succeeded, 2, null), (job.Status, job.AttemptCount, job.LastError));
        Assert.Equal("/" + job.Prefix, job.SiteUrl);
        Assert.Equal(tenantId, _store.Host.GetSettings(job.TenantName).TenantId);
        await AssertLinkedAsync(job);
    }

    /// <summary>
    /// What the defect left in a store: the site runs, its subscription names it and the job that created it, and the job was
    /// abandoned because the site's own name is in use. The upgrade queues the job, and the next sweep records the site.
    /// </summary>
    [Fact]
    public async Task ASiteTheDefectLeftWithAnAbandonedJob_IsRecordedAfterTheUpgrade()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);
        await SoldSiteStore.ForgetSiteAsync(_store.Host, bought, keepEntitlement: true);
        await SoldSiteStore.RemoveSetUpMarkAsync(_store.Host, bought.TenantName);
        await _store.InStoreAsync(async services =>
        {
            var jobs = services.GetRequiredService<ITenantProvisioningJobStore>();
            var job = await jobs.FindByIdAsync(bought.ItemId, cancellationToken);

            job.Status = TenantProvisioningStatus.Abandoned;
            job.AttemptCount = 5;
            job.LastError = $"The site name '{job.TenantName}' is already in use.";
            job.ProtectedAdminPassword = null;
            await jobs.UpdateAsync(job, cancellationToken);

            return job;
        });

        // Act
        var queued = await _store.InStoreAsync(services => UnrecordedSiteUpgrade.QueueAbandonedAsync(
            services.GetRequiredService<ISession>(),
            services.GetRequiredService<ITenantProvisioningJobStore>(),
            services.GetRequiredService<TenantProvisioningFollowUp>(),
            cancellationToken));
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert
        Assert.Equal(1, queued);

        var job = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal((TenantProvisioningStatus.Succeeded, "/" + job.Prefix, null), (job.Status, job.SiteUrl, job.LastError));
        Assert.Contains(">Ready<", await customer.GetStringAsync("Admin/my-sites", cancellationToken), StringComparison.Ordinal);
        await AssertLinkedAsync(job);
    }

    /// <summary>
    /// The site runs and names the job that saved it, but nothing tells whether that job or a person finished it. Staff
    /// decide, with the 'Mark as created' button.
    /// </summary>
    [Fact]
    public async Task ASiteNothingShowsTheJobFinished_WaitsForStaff_WhoLinkItWithMarkAsCreated()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);
        await SoldSiteStore.ForgetSiteAsync(_store.Host, bought);
        await SoldSiteStore.RemoveSetUpMarkAsync(_store.Host, bought.TenantName);

        // Act 1: the next attempt.
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert 1
        var abandoned = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal(TenantProvisioningStatus.Abandoned, abandoned.Status);
        Assert.Contains("'Mark as created'", abandoned.LastError, StringComparison.Ordinal);
        Assert.Empty((await _store.FindSubscriptionAsync(abandoned.SubscriptionId)).Entitlements);

        // Act 2: staff type the site's address and press the button.
        using var staff = await _store.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: cancellationToken);
        var form = TestForm.Read(await staff.GetStringAsync("Admin/provisioning?status=Abandoned", cancellationToken), $"/MarkCreated/{bought.ItemId}");
        var siteUrl = new Uri(_store.Host.BaseAddress, bought.Prefix).ToString();
        var fields = form.Fields.Select(field => field.Key == "siteUrl" ? new KeyValuePair<string, string>(field.Key, siteUrl) : field);
        using var content = new FormUrlEncodedContent(fields);
        using var marked = await staff.PostAsync(form.Action, content, cancellationToken);

        // Assert 2: the customer has the site, and it is linked to the subscription.
        Assert.Equal(HttpStatusCode.Redirect, marked.StatusCode);

        var job = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal((TenantProvisioningStatus.Succeeded, siteUrl), (job.Status, job.SiteUrl));
        Assert.Contains($"href=\"{siteUrl}\"", await customer.GetStringAsync("Admin/my-sites", cancellationToken), StringComparison.Ordinal);
        await AssertLinkedAsync(job);
    }

    // The subscription names the site, its job and its tenant id, which is what billing suspends it by.
    private async Task AssertLinkedAsync(TenantProvisioningJob job)
    {
        var entitlement = Assert.Single((await _store.FindSubscriptionAsync(job.SubscriptionId)).Entitlements);

        Assert.Equal((SubscriptionConstants.EntitlementKinds.Tenant, job.TenantName), (entitlement.Kind, entitlement.Value));
        Assert.Equal(job.ItemId, entitlement.Data[SubscriptionConstants.EntitlementData.ProvisioningJobId]);
        Assert.Equal(_store.Host.GetSettings(job.TenantName).TenantId, entitlement.Data[SubscriptionConstants.EntitlementData.TenantId]);
    }
}
