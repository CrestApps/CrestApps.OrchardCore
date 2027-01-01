using System.Net;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;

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
    /// abandoned because the site's own name is in use. The first sweep after the store starts records the site.
    /// </summary>
    [Fact]
    public async Task ASiteTheDefectLeftWithAnAbandonedJob_IsRecordedOnceTheStoreStarts()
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

        // Act: the store starts again, on the version that has the fix.
        await _store.Host.ShellHost.ReleaseShellContextAsync(_store.Host.GetSettings(ShellSettings.DefaultShellName));
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert
        var job = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal((TenantProvisioningStatus.Succeeded, "/" + job.Prefix, null), (job.Status, job.SiteUrl, job.LastError));
        Assert.Contains(">Ready<", await customer.GetStringAsync("Admin/my-sites", cancellationToken), StringComparison.Ordinal);
        await AssertLinkedAsync(job);
    }

    /// <summary>
    /// The setup fails, and the host finishes its leftover in Orchard Core's setup wizard. The site names the job that saved
    /// it, but not as the one that set it up, so the job doesn't take it for its own.
    /// </summary>
    [Fact]
    public async Task ASiteAPersonFinishedInTheSetupWizard_AfterTheJobsSetupFailed_IsNotTakenForTheJobs()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Arrange: a folder where the site's database file belongs, so Orchard Core's setup can't open it.
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer);
        var shells = _store.Host.Services.GetRequiredService<IOptions<ShellOptions>>().Value;
        var database = Path.Combine(shells.ShellsApplicationDataPath, shells.ShellsContainerName, bought.TenantName, "OrchardCore.db");
        Directory.CreateDirectory(database);

        await SoldSiteStore.RunProvisioningAsync(_store.Host);
        var failed = await _store.FindJobAsync(bought.ItemId);
        var leftover = _store.Host.GetSettings(bought.TenantName);

        // Assert 1: the failed setup left no mark, neither in memory nor in storage.
        Assert.Equal(TenantProvisioningStatus.Failed, failed.Status);
        Assert.Equal(TenantState.Uninitialized, leftover.State);
        await AssertNotMarkedAsync(bought);

        // Act 1: the host opens the wizard with the link only the host can make, and finishes the site.
        Directory.Delete(database);
        await FinishInTheWizardAsync(leftover);

        // Assert 2
        Assert.Equal(TenantState.Running, _store.Host.GetSettings(bought.TenantName).State);
        await AssertNotMarkedAsync(bought);

        // Act 2: the job's next attempt.
        await SoldSiteStore.MakeDueAsync(_store.Host, bought.ItemId);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert 3
        var job = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal(TenantProvisioningStatus.Failed, job.Status);
        Assert.Contains("nothing shows that this job finished it", job.LastError, StringComparison.Ordinal);
        Assert.Empty((await _store.FindSubscriptionAsync(job.SubscriptionId)).Entitlements);
        Assert.DoesNotContain(">Ready<", await customer.GetStringAsync("Admin/my-sites", cancellationToken), StringComparison.Ordinal);
    }

    /// <summary>
    /// Billing suspends the site as it is recorded, and the database refuses to save that. The next attempt still knows that
    /// billing did it and not a person, records the site, and the site comes back on for the customer who paid meanwhile.
    /// </summary>
    [Fact]
    public async Task ASiteBillingSuspendedWhileItCouldNotBeRecorded_ComesBackOnceTheCustomerPaid()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer);
        await _store.InStoreAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().PauseAsync(bought.SubscriptionId, "Test", cancellationToken));
        await SoldSiteStore.RefuseSubscriptionChangesAsync(_store.Host, refused: true);

        // Act 1
        try
        {
            await SoldSiteStore.RunProvisioningAsync(_store.Host);
        }
        finally
        {
            await SoldSiteStore.RefuseSubscriptionChangesAsync(_store.Host, refused: false);
        }

        // Assert 1
        var open = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal(TenantProvisioningStatus.Failed, open.Status);
        Assert.Contains("could not be recorded with its subscription", open.LastError, StringComparison.Ordinal);
        Assert.Equal(TenantState.Disabled, _store.Host.GetSettings(bought.TenantName).State);

        // Act 2: the customer pays, and the job is tried again.
        await _store.InStoreAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().ResumeAsync(bought.SubscriptionId, cancellationToken));
        await SoldSiteStore.MakeDueAsync(_store.Host, bought.ItemId);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert 2
        var job = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal((TenantProvisioningStatus.Succeeded, null), (job.Status, job.LastError));
        Assert.Equal(TenantState.Running, _store.Host.GetSettings(bought.TenantName).State);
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
        await SoldSiteStore.ForgetSiteAsync(_store.Host, bought, attempts: 4);
        await SoldSiteStore.RemoveSetUpMarkAsync(_store.Host, bought.TenantName);

        // Act 1: the last attempt.
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert 1
        var abandoned = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal(TenantProvisioningStatus.Abandoned, abandoned.Status);
        Assert.Contains("'Mark as created'", abandoned.LastError, StringComparison.Ordinal);
        Assert.Empty((await _store.FindSubscriptionAsync(abandoned.SubscriptionId)).Entitlements);

        // Act 2: staff press the button while the database refuses to save it.
        using var staff = await _store.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: cancellationToken);
        await SoldSiteStore.RefuseSubscriptionChangesAsync(_store.Host, refused: true);

        try
        {
            Assert.Contains("The job could not be saved.", await MarkAsCreatedAsync(staff, bought), StringComparison.Ordinal);
            Assert.Equal(TenantProvisioningStatus.Abandoned, (await _store.FindJobAsync(bought.ItemId)).Status);
        }
        finally
        {
            await SoldSiteStore.RefuseSubscriptionChangesAsync(_store.Host, refused: false);
        }

        // Act 3: staff type the site's address and press it again.
        var siteUrl = new Uri(_store.Host.BaseAddress, bought.Prefix).ToString();
        await MarkAsCreatedAsync(staff, bought, siteUrl);

        // Assert 3: the customer has the site, and it is linked to the subscription.
        var job = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal((TenantProvisioningStatus.Succeeded, siteUrl), (job.Status, job.SiteUrl));
        Assert.Contains($"href=\"{siteUrl}\"", await customer.GetStringAsync("Admin/my-sites", cancellationToken), StringComparison.Ordinal);
        await AssertLinkedAsync(job);
    }

    /// <summary>
    /// Staff mark the site of a paused subscription as created. Billing suspends it, and the database refuses to save the job.
    /// Once the job is saved, the site still comes back on for the customer who resumes.
    /// </summary>
    [Fact]
    public async Task ASiteSuspendedWhileMarkAsCreatedCouldNotBeSaved_ComesBackOnceTheCustomerPaid()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);
        await SoldSiteStore.ForgetSiteAsync(_store.Host, bought, attempts: 4);
        await SoldSiteStore.RemoveSetUpMarkAsync(_store.Host, bought.TenantName);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);
        await _store.InStoreAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().PauseAsync(bought.SubscriptionId, "Test", cancellationToken));
        using var staff = await _store.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: cancellationToken);

        // Act 1
        await SoldSiteStore.RefuseSubscriptionChangesAsync(_store.Host, refused: true);

        try
        {
            Assert.Contains("The job could not be saved.", await MarkAsCreatedAsync(staff, bought), StringComparison.Ordinal);
        }
        finally
        {
            await SoldSiteStore.RefuseSubscriptionChangesAsync(_store.Host, refused: false);
        }

        // Assert 1
        Assert.Equal(TenantProvisioningStatus.Abandoned, (await _store.FindJobAsync(bought.ItemId)).Status);
        Assert.Equal(TenantState.Disabled, _store.Host.GetSettings(bought.TenantName).State);

        // Act 2: staff press it again, and the customer resumes.
        var page = await MarkAsCreatedAsync(staff, bought);
        await _store.InStoreAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().ResumeAsync(bought.SubscriptionId, cancellationToken));

        // Assert 2
        Assert.Contains("The job was marked as created.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("The site is disabled.", page, StringComparison.Ordinal);

        var job = await _store.FindJobAsync(bought.ItemId);

        Assert.Equal((TenantProvisioningStatus.Succeeded, "/" + bought.Prefix), (job.Status, job.SiteUrl));
        Assert.Equal(TenantState.Running, _store.Host.GetSettings(bought.TenantName).State);
        await AssertLinkedAsync(job);
    }

    // Staff press 'Mark as created' on the page, with the site's address or without one. Returns the page they see next.
    private static async Task<string> MarkAsCreatedAsync(HttpClient staff, TenantProvisioningJob job, string siteUrl = "")
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var form = TestForm.Read(await staff.GetStringAsync("Admin/provisioning?status=Abandoned", cancellationToken), $"/MarkCreated/{job.ItemId}");
        var fields = form.Fields.Select(field => field.Key == "siteUrl" ? new KeyValuePair<string, string>(field.Key, siteUrl) : field);
        using var content = new FormUrlEncodedContent(fields);
        using var response = await staff.PostAsync(form.Action, content, cancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        return await staff.GetStringAsync("Admin/provisioning", cancellationToken);
    }

    /// <summary>
    /// Issue 1799: the store's rules changed after the customer paid, so the site is refused. Staff give it up, which leaves
    /// them the refund to make: the payment issue is saved together with the job, and the subscription goes on.
    /// </summary>
    [Fact]
    public async Task APaidSiteTheStoreRefuses_CanBeGivenUpByStaff_AndLeavesThemTheRefund()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer);
        await SoldSiteStore.ReservePrefixAsync(_store.Host, bought.Prefix);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        Assert.True((await _store.FindJobAsync(bought.ItemId)).IsWaitingForPerson);

        using (var staff = await _store.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: cancellationToken))
        {
            Assert.Contains(bought.TenantName, await staff.GetStringAsync("Admin/provisioning?status=NeedsAttention", cancellationToken), StringComparison.Ordinal);
            Assert.DoesNotContain(bought.TenantName, await staff.GetStringAsync("Admin/provisioning?status=Failed", cancellationToken), StringComparison.Ordinal);
        }

        // Act
        await PressAsync("Abandon", bought, cancellationToken);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert
        var job = await _store.FindJobAsync(bought.ItemId);
        var issue = Assert.Single(await FindIssuesAsync(bought));

        Assert.Equal((TenantProvisioningStatus.Abandoned, null, null), (job.Status, job.ProtectedAdminPassword, job.NextAttemptUtc));
        Assert.Equal((PaymentIssueKinds.OrderNotDelivered, null), (issue.Kind, issue.Amount));
        Assert.Contains("onboarding rules", issue.Error, StringComparison.Ordinal);
        Assert.Equal(SubscriptionStatus.Active, (await _store.FindSubscriptionAsync(job.SubscriptionId)).Status);
        Assert.Null(_store.Host.GetSettings(bought.TenantName));
        Assert.Contains(">Needs help<", await customer.GetStringAsync("Admin/my-sites", cancellationToken), StringComparison.Ordinal);
    }

    /// <summary>
    /// Issue 1799: a site bought with Pay Later whose payment nothing here was told of. Staff who give it up are kept from
    /// it: the site is created. One that isn't paid for is given up.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASiteWaitingForItsPayment_IsGivenUpByStaffOnlyWhenItIsNotPaidFor(bool paid)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer, payLater: true);

        if (paid)
        {
            await SoldSiteStore.PayUnnoticedAsync(_store.Host, bought);
        }

        // Act
        await PressAsync("Abandon", bought, cancellationToken);
        await SoldSiteStore.RunProvisioningAsync(_store.Host);

        // Assert
        Assert.Equal(paid ? TenantProvisioningStatus.Succeeded : TenantProvisioningStatus.Abandoned, (await _store.FindJobAsync(bought.ItemId)).Status);
        Assert.Equal(paid, _store.Host.GetSettings(bought.TenantName) is not null);
        Assert.Empty(await FindIssuesAsync(bought));
    }

    // Presses a button of the job's row on 'Site provisioning'.
    private async Task PressAsync(string action, TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        using var staff = await _store.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: cancellationToken);
        var form = TestForm.Read(await staff.GetStringAsync("Admin/provisioning", cancellationToken), $"/{action}/{job.ItemId}");
        using var content = new FormUrlEncodedContent(form.Fields);
        using var response = await staff.PostAsync(form.Action, content, cancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private Task<PaymentIssue[]> FindIssuesAsync(TenantProvisioningJob job)
        => _store.InStoreAsync(async services => (await services.GetRequiredService<IPaymentIssueStore>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(issue => issue.ReferenceId == job.CheckoutSessionId)
            .ToArray());

    // The site names the job that saved it, and no job as the one whose setup finished it.
    private async Task AssertNotMarkedAsync(TenantProvisioningJob job)
    {
        using var stored = (await _store.Host.Services.GetRequiredService<IShellSettingsManager>().LoadSettingsAsync(job.TenantName)).AsDisposable();

        foreach (var settings in new[] { _store.Host.GetSettings(job.TenantName), stored })
        {
            Assert.Equal(job.ItemId, settings[SubscriptionConstants.ProvisioningJobSetting]);
            Assert.Null(settings[SubscriptionConstants.SetUpByJobSetting]);
        }
    }

    // Finishes an uninitialized site as the host does, with the setup link of the Tenants page.
    private async Task FinishInTheWizardAsync(ShellSettings leftover)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var token = await _store.InStoreAsync(services => Task.FromResult(services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("Tokens")
            .ToTimeLimitedDataProtector()
            .Protect(leftover["Secret"], TimeSpan.FromHours(1))));

        using var host = await _store.Host.CreateClientAsync(new Uri(_store.Host.BaseAddress, leftover.RequestUrlPrefix + "/"), cancellationToken: cancellationToken);
        var form = TestForm.Read(await host.GetStringAsync("?token=" + Uri.EscapeDataString(token), cancellationToken), "/" + leftover.RequestUrlPrefix);
        var entered = new Dictionary<string, string>
        {
            ["SiteName"] = "Finished by hand",
            ["UserName"] = "somebody",
            ["Email"] = "somebody@example.com",
            ["Password"] = TestSiteLogin.Password,
            ["PasswordConfirmation"] = TestSiteLogin.Password,
        };
        var fields = form.Fields.Where(field => !entered.ContainsKey(field.Key)).Concat(entered);

        using var content = new FormUrlEncodedContent(fields);
        using var response = await host.PostAsync(form.Action, content, cancellationToken);

        Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"The wizard answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(cancellationToken)}");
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
