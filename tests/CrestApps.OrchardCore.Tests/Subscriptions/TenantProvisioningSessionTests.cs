using CrestApps.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Workflows.Events;
using CrestApps.OrchardCore.Subscriptions.Migrations;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.Tasks;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Abstractions.Setup;
using OrchardCore.Admin;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Setup.Services;
using OrchardCore.Workflows.Services;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Issue 1808: a paid site was created and ran, but its job was never recorded as created. The claim on the job is
/// committed before the site is set up, which makes the session forget the job; the rules checked during the setup read
/// the buyer's jobs, so the session then tracked another copy, and saving the first one threw. These tests run the stores
/// on a real SQLite session, because a store in memory has no such copies, and Orchard Core's real <see cref="ShellHost"/>.
/// </summary>
public sealed class TenantProvisioningSessionTests : IAsyncLifetime
{
    private const string SiteName = "bluebird";
    private const string JobId = "job-1";

    private static readonly DateTime _now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
    private static readonly EphemeralDataProtectionProvider _protection = new();

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-sold-site-{Guid.NewGuid():N}.db");
    private readonly InMemoryShellSettingsManager _tenants = new();
    private readonly RecordingLifecycleHandler _lifecycle = new();
    private readonly List<string> _raised = [];
    private readonly List<string> _log = [];
    private Func<Task> _onRaised;
    private Action _onScope;
    private ISession _callersSession;
    private CancellationToken _stopping = TestContext.Current.CancellationToken;
    private IStore _store;
    private ShellHost _shellHost;
    private OrchardLikeSetupService _setup;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new TenantProvisioningJobIndexProvider()], SubscriptionConstants.TenantProvisioningCollectionName);
        _store.RegisterIndexes([new SubscriptionRecordIndexProvider()], SubscriptionConstants.SubscriptionCollectionName);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(SubscriptionConstants.TenantProvisioningCollectionName, TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(SubscriptionConstants.SubscriptionCollectionName, TestContext.Current.CancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await new TenantProvisioningJobMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await new SubscriptionRecordMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        _shellHost = new ShellHost(_tenants, Mock.Of<IShellContextFactory>(), new RunningShellTable(), Mock.Of<IExtensionManager>(), NullLogger<ShellHost>.Instance);
        _setup = new OrchardLikeSetupService(_shellHost);
        _lifecycle.Apply = ApplyAsync;

        var store = new ShellSettings { Name = ShellSettings.DefaultShellName }.AsRunning();
        await _tenants.SaveSettingsAsync(store);
        await _shellHost.ReloadShellContextAsync(store, eventSource: false);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// The defect of the issue needs a buyer: only then do the rules read the buyer's jobs, this one included.
    /// </summary>
    [Theory]
    [InlineData("buyer-1")]
    [InlineData(null)]
    public async Task ProvisionAsync_WhenTheSiteIsCreated_RecordsItOnTheFirstAttempt(string ownerId)
    {
        // Arrange
        await SeedAsync(ownerId);

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);

        var job = await LoadJobAsync();

        Assert.Equal(TenantProvisioningStatus.Succeeded, job.Status);
        Assert.Equal(1, job.AttemptCount);
        Assert.Equal("/" + SiteName, job.SiteUrl);
        Assert.Equal(_now, job.CompletedUtc);
        Assert.Null(job.ProtectedAdminPassword);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// The error of a setup that failed was lost the same way, so staff saw a job that is being created and no reason. It is
    /// kept too when a database error during the setup cancelled the session of the attempt.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProvisionAsync_WhenTheSetupFails_RecordsTheError(bool cancelsTheSession)
    {
        // Arrange
        await SeedAsync("buyer-1");
        _setup.Error = "The recipe failed.";
        _setup.DuringSetup = () => cancelsTheSession ? CurrentSession.CancelAsync() : Task.CompletedTask;

        // Act
        await ProvisionAsync();

        // Assert
        var job = await LoadJobAsync();

        Assert.Equal(TenantProvisioningStatus.Failed, job.Status);
        Assert.Contains("The recipe failed.", job.LastError);
        Assert.NotNull(job.ProtectedAdminPassword);
    }

    /// <summary>
    /// Orchard Core starts the new site once it is saved as finished. When that fails the setup fails, but the site exists:
    /// on the last attempt the job was given up for it.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSetupFailsAfterTheSiteWasFinished_RecordsTheSite()
    {
        // Arrange
        await SeedAsync("buyer-1", job =>
        {
            job.Status = TenantProvisioningStatus.Failed;
            job.AttemptCount = 4;
        });
        _setup.AfterSetup = () => throw new TimeoutException("The site could not be started.");

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal([SubscribedTenantSetupSucceededEvent.EventName], _raised);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A setup can outlive the lock of its attempt. What another attempt made of the job meanwhile is not overwritten.
    /// </summary>
    [Theory]
    [InlineData(TenantProvisioningStatus.Succeeded, 1)]
    [InlineData(TenantProvisioningStatus.Running, 2)]
    public async Task ProvisionAsync_WhenAnotherAttemptTookTheJob_LeavesItAlone(TenantProvisioningStatus takenStatus, int takenAttempts)
    {
        // Arrange
        await SeedAsync("buyer-1");
        _setup.Error = "The database already has tables.";
        _setup.DuringSetup = async () =>
        {
            await using var other = _store.CreateSession();
            var jobs = CreateJobStore(other);
            var job = await jobs.FindByIdAsync(JobId, TestContext.Current.CancellationToken);

            job.Status = takenStatus;
            job.AttemptCount = takenAttempts;
            await jobs.UpdateAsync(job, TestContext.Current.CancellationToken);
            await other.SaveChangesAsync(TestContext.Current.CancellationToken);
        };

        // Act
        var status = await ProvisionAsync();

        // Assert
        var job = await LoadJobAsync();

        Assert.Equal((takenStatus, takenStatus, takenAttempts, null), (status, job.Status, job.AttemptCount, job.LastError));
        Assert.Empty(_raised);
    }

    /// <summary>
    /// The same, when the site was created: it exists, so it is recorded although the job was closed for it meanwhile.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheJobWasAbandonedDuringTheSetup_RecordsTheSiteThatWasCreated()
    {
        // Arrange
        await SeedAsync("buyer-1");
        _setup.DuringSetup = async () =>
        {
            await using var other = _store.CreateSession();
            var jobs = CreateJobStore(other);
            var job = await jobs.FindByIdAsync(JobId, TestContext.Current.CancellationToken);

            job.Status = TenantProvisioningStatus.Abandoned;
            job.ProtectedAdminPassword = null;
            await jobs.UpdateAsync(job, TestContext.Current.CancellationToken);
            await other.SaveChangesAsync(TestContext.Current.CancellationToken);
        };

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// The sweep builds several sites with one session. A database error of the first cancels it, and the claim and the
    /// outcome of the next one were lost.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheCallersSessionWasCancelled_RecordsTheSite()
    {
        // Arrange
        await SeedAsync("buyer-1");

        // Act
        var status = await ProvisionAsync(before: () => CurrentSession.CancelAsync());

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal(1, (await LoadJobAsync()).AttemptCount);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// The outcome was saved, and only what followed it failed. The second try finds the attempt's own outcome, so it is
    /// told once.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheScopeFailsAfterTheOutcomeWasSaved_StillTellsOfTheSite()
    {
        // Arrange
        await SeedAsync("buyer-1");

        var failed = false;
        _onScope = () => ShellScope.RegisterBeforeDispose(async _ =>
        {
            if (!failed && (await LoadJobAsync()).Status == TenantProvisioningStatus.Succeeded)
            {
                failed = true;

                throw new InvalidOperationException("The connection was closed.");
            }
        });

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.True(failed);
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal([SubscribedTenantSetupSucceededEvent.EventName], _raised);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A purchase the store's rules refuse is still refused, and says why.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheRulesRefuseTheSite_RecordsTheErrorAndCreatesNothing()
    {
        // Arrange: a prefix of the buyer's choosing, which the store doesn't offer.
        await SeedAsync("buyer-1", job => job.Prefix = "admin");

        // Act
        await ProvisionAsync();

        // Assert
        var job = await LoadJobAsync();

        Assert.Equal(0, _setup.Runs);
        Assert.Equal(TenantProvisioningStatus.Failed, job.Status);
        Assert.Contains("not allowed by the store's onboarding rules (Prefix: ", job.LastError);
        Assert.Equal(_now.AddHours(1), job.NextAttemptUtc);
    }

    /// <summary>
    /// The outcome is recorded whatever the setup did with the session: a query that reads the job, a commit, or both.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSetupReadsTheJobAndCommitsTheSession_StillRecordsTheSite()
    {
        // Arrange
        await SeedAsync("buyer-1");
        _setup.DuringSetup = async () =>
        {
            var jobs = CreateJobStore(CurrentSession);

            await jobs.GetOpenAsync(TestContext.Current.CancellationToken);
            await CurrentSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            await jobs.GetAllAsync(TestContext.Current.CancellationToken);
        };

        // Act
        await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// What follows from the created site can commit the session and read the job too, such as a workflow with a Commit
    /// Transaction task that runs because the subscription lapsed while its site was being built.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenAHandlerCommitsTheSessionAndReadsTheJob_StillRecordsTheSite()
    {
        // Arrange: the subscription was activated after the job was recorded, so the job doesn't name it yet.
        await SeedAsync("buyer-1", job => job.SubscriptionId = null, subscription => subscription.Status = SubscriptionStatus.Paused);
        _lifecycle.OnChanged = async () =>
        {
            await CurrentSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            await CreateJobStore(CurrentSession).GetByCheckoutSessionAsync("session-1", TestContext.Current.CancellationToken);
        };

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Single(_lifecycle.Contexts);

        var job = await LoadJobAsync();

        Assert.Equal(TenantProvisioningStatus.Succeeded, job.Status);
        Assert.Equal("sub-1", job.SubscriptionId);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// The process can die after Orchard saved the finished site and before the job was saved. The next attempt records that
    /// site instead of reporting its name as taken, and doesn't set it up again.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_AfterACrashOnceTheSiteWasCreated_RecordsThatSite()
    {
        // Arrange
        await SeedAsync("buyer-1");
        using var stopping = new CancellationTokenSource();
        _stopping = stopping.Token;
        _setup.AfterSetup = () =>
        {
            stopping.Cancel();
            stopping.Token.ThrowIfCancellationRequested();
        };

        await Assert.ThrowsAsync<OperationCanceledException>(ProvisionAsync);

        var crashed = await LoadJobAsync();
        var tenantId = _tenants.Saved[SiteName].TenantId;

        // Act
        _setup.AfterSetup = null;
        _stopping = TestContext.Current.CancellationToken;
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Running, crashed.Status);
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal(1, _setup.Runs);
        Assert.Equal(tenantId, _tenants.Saved[SiteName].TenantId);
        Assert.Equal("/" + SiteName, (await LoadJobAsync()).SiteUrl);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A site that exists is never given up as "not created" because its subscription ended meanwhile: it is recorded, and
    /// the subscription's handlers are told, which suspend it.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_AfterACrashOnceTheSiteWasCreated_WhenTheSubscriptionEndedSince_RecordsAndSuspendsTheSite()
    {
        // Arrange
        await SeedAsync("buyer-1", configureSubscription: subscription =>
        {
            subscription.Status = SubscriptionStatus.Expired;
            subscription.CurrentPeriodEndUtc = _now.AddDays(-1);
        });
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId);

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal("sub-1", Assert.Single(_lifecycle.Contexts).Subscription.ItemId);
        Assert.Empty(_raised);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A retry records only a site its own job finished: never one another job set up, one a person made under the name, or
    /// one whose setup is still running.
    /// </summary>
    [Theory]
    [InlineData("job-of-another-buyer", "job-of-another-buyer", false)]
    [InlineData(null, null, false)]
    [InlineData(JobId, JobId, true)]
    public async Task ProvisionAsync_WhenTheSiteIsNotThisJobsOwn_NeverAdoptsIt(string savedBy, string setUpBy, bool initializing)
    {
        // Arrange
        await SeedAsync("buyer-1");
        await AddTenantAsync(savedBy, setUpBy);

        if (initializing)
        {
            Assert.True(_shellHost.TryGetSettings(SiteName, out var running));
            running.AsInitializing();
        }

        // Act
        await ProvisionAsync();

        // Assert
        var job = await LoadJobAsync();

        Assert.Equal(TenantProvisioningStatus.Failed, job.Status);
        Assert.Equal(0, _setup.Runs);
        Assert.Empty((await LoadSubscriptionAsync()).Entitlements);
    }

    /// <summary>
    /// A setup that fails leaves no trace that this job finished the site, so a person who finishes the leftover in the
    /// setup wizard is not taken for it.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSetupFails_DoesNotMarkTheSiteAsSetUp()
    {
        // Arrange
        await SeedAsync("buyer-1");
        _setup.Error = "The recipe failed.";

        // Act
        await ProvisionAsync();

        // Assert
        Assert.True(_shellHost.TryGetSettings(SiteName, out var leftover));
        Assert.True(leftover.IsUninitialized());
        Assert.Equal(JobId, leftover[SubscriptionConstants.ProvisioningJobSetting]);
        Assert.Null(leftover[SubscriptionConstants.SetUpByJobSetting]);
        Assert.Null(_tenants.Saved[SiteName][SubscriptionConstants.SetUpByJobSetting]);
    }

    /// <summary>
    /// The stores the defect left with a running site and a job that failed because the site's own name is in use. The
    /// subscription was saved without the job, and names the job that created the site, so the site is recorded on the next
    /// attempt, and suspended when its subscription ended meanwhile. An abandoned job is queued for it. Only the owner of a
    /// site that runs on is told that it is ready.
    /// </summary>
    [Theory]
    [InlineData(TenantProvisioningStatus.Running, SubscriptionStatus.Active)]
    [InlineData(TenantProvisioningStatus.Failed, SubscriptionStatus.Active)]
    [InlineData(TenantProvisioningStatus.Failed, SubscriptionStatus.Expired)]
    [InlineData(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Active)]
    [InlineData(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Expired)]
    public async Task ASiteLeftUnrecordedByTheDefect_IsRecorded_WhenItsSubscriptionNamesTheJob(TenantProvisioningStatus status, SubscriptionStatus subscriptionStatus)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(status, subscriptionStatus, subscription => subscription.Entitlements.Add(CreateEntitlement(JobId, _tenants.Saved[SiteName].TenantId)));

        // Act
        var queued = await QueueUnrecordedAsync();
        var outcome = await ProvisionAsync();

        // Assert
        Assert.Equal(status == TenantProvisioningStatus.Abandoned ? 1 : 0, queued);
        Assert.Equal(TenantProvisioningStatus.Succeeded, outcome);
        Assert.Equal(0, _setup.Runs);

        var job = await LoadJobAsync();

        Assert.Equal((TenantProvisioningStatus.Succeeded, "/" + SiteName, null), (job.Status, job.SiteUrl, job.LastError));
        Assert.Equal(status == TenantProvisioningStatus.Abandoned ? 1 : 2, job.AttemptCount);
        await AssertLinkedAsync();
        Assert.Equal(subscriptionStatus == SubscriptionStatus.Active ? 0 : 1, _lifecycle.Contexts.Count);
        Assert.Equal(subscriptionStatus == SubscriptionStatus.Active ? [SubscribedTenantSetupSucceededEvent.EventName] : [], _raised);
    }

    /// <summary>
    /// A person disabled the site, such as one whose job said that its name is in use, or billing did just before the process
    /// stopped. Nothing tells which: billing's mark stays when a person switches the site on and off again. Showing the
    /// customer a site that doesn't answer helps nobody, so the job waits for staff, who enable the site; one that was given
    /// up is not queued before that.
    /// </summary>
    [Theory]
    [InlineData(TenantProvisioningStatus.Failed, null)]
    [InlineData(TenantProvisioningStatus.Failed, "true")]
    [InlineData(TenantProvisioningStatus.Abandoned, null)]
    public async Task ASiteThatWasDisabled_IsRecordedOnceItIsEnabled(TenantProvisioningStatus status, string billingMark)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId, configure: tenant =>
        {
            tenant.AsDisabled();
            tenant[SubscriptionConstants.SuspendedBySubscriptionSetting] = billingMark;
        });
        await SeedStuckAsync(status, SubscriptionStatus.Active);

        // Act
        var queued = await QueueUnrecordedAsync();
        await ProvisionAsync();

        // Assert
        var job = await LoadJobAsync();

        Assert.Equal(0, queued);
        Assert.Equal(status, job.Status);
        Assert.Contains(status == TenantProvisioningStatus.Abandoned ? "already in use" : "it is disabled", job.LastError);
        Assert.Empty((await LoadSubscriptionAsync()).Entitlements);

        // Act: staff enable it.
        Assert.True(_shellHost.TryGetSettings(SiteName, out var site));
        await _shellHost.UpdateShellSettingsAsync(site.AsRunning());
        await QueueUnrecordedAsync();
        await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// Billing suspends a site while its job is being recorded, and that is not saved. Saved again, billing still knows that
    /// it suspended the site, whatever an earlier attempt kept: once the customer pays, the site comes back on.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("version-of-an-earlier-attempt")]
    public async Task ASiteBillingSuspendsWhileItIsRecorded_ComesBackWhenTheCustomerPays_AlsoWhenTheFirstSaveFailed(string earlierVersion)
    {
        // Arrange
        await SeedAsync("buyer-1", job => job.SuspendedTenantVersionId = earlierVersion, subscription => subscription.Status = SubscriptionStatus.Paused);
        _lifecycle.OnChanged = () => _lifecycle.Contexts.Count == 1 ? CurrentSession.CancelAsync() : Task.CompletedTask;

        // Act
        var status = await ProvisionAsync();
        var suspended = _tenants.Saved[SiteName].IsDisabled();
        var saves = _lifecycle.Contexts.Count;
        await PayAsync();

        // Assert
        Assert.Equal((TenantProvisioningStatus.Succeeded, true, 2), (status, suspended, saves));
        Assert.True(_tenants.Saved[SiteName].IsRunning());
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A workflow told of the new site can fail on the database, which cancels the session, or only shows when the unit of
    /// work closes. The site stays recorded, nobody who retried the job gets an error for it, and the customer isn't told
    /// of it again.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProvisionAsync_WhenAWorkflowFailsOnTheDatabase_KeepsTheSiteRecorded_AndTellsOnce(bool asTheScopeCloses)
    {
        // Arrange
        await SeedAsync("buyer-1");
        _onRaised = () =>
        {
            if (!asTheScopeCloses)
            {
                return CurrentSession.CancelAsync();
            }

            ShellScope.RegisterBeforeDispose(_ => throw new InvalidOperationException("The commit failed."));

            return Task.CompletedTask;
        };

        // Act
        await ProvisionAsync();
        await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        Assert.Equal([SubscribedTenantSetupSucceededEvent.EventName], _raised);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A database error while the site is linked to its subscription cancels the session, which then saves nothing and
    /// doesn't say so. The outcome is saved again at once.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheOutcomeIsNotSaved_SavesItAgain()
    {
        // Arrange
        await SeedAsync("buyer-1", configureSubscription: subscription => subscription.Status = SubscriptionStatus.Paused);
        _lifecycle.OnChanged = () => _lifecycle.Contexts.Count == 1 ? CurrentSession.CancelAsync() : Task.CompletedTask;

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal((1, 2), (_setup.Runs, _lifecycle.Contexts.Count));
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A site is never closed as created without its subscription, which could then not suspend it. While the two can't be
    /// saved the job is retried and says why, nobody is told, and the attempt that can save them links the site. The same
    /// goes for a site that exists although its setup reported an error.
    /// </summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(4, false)]
    [InlineData(0, true)]
    public async Task ProvisionAsync_WhenTheSiteCannotBeLinked_KeepsTheJobOpen_UntilItCan(int earlierAttempts, bool failsToStart)
    {
        // Arrange
        await SeedAsync("buyer-1", job => job.AttemptCount = earlierAttempts, subscription => subscription.Status = SubscriptionStatus.Paused);
        _lifecycle.OnChanged = () => CurrentSession.CancelAsync();
        _setup.AfterSetup = failsToStart ? () => throw new TimeoutException("The site could not be started.") : null;

        // Act
        var status = await ProvisionAsync();
        var open = await LoadJobAsync();
        var raisedWhileOpen = _raised.Count;

        _lifecycle.OnChanged = null;
        await ProvisionAsync();

        // Assert
        Assert.Equal((TenantProvisioningStatus.Failed, TenantProvisioningStatus.Failed, 0), (status, open.Status, raisedWhileOpen));
        Assert.Contains("could not be recorded with its subscription", open.LastError);
        Assert.Equal(1, open.AttemptCount);
        Assert.NotNull(open.NextAttemptUtc);
        Assert.NotNull(open.ProtectedAdminPassword);
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        Assert.Equal(1, _setup.Runs);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// The subscription ended and its site can't be suspended, such as while the tenants can't be saved. Closing the job would
    /// leave the site running with nothing left to suspend it, so it stays open until that works.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSiteCannotBeSuspended_KeepsTheJobOpen_UntilItCan()
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId);
        await SeedStuckAsync(TenantProvisioningStatus.Failed, SubscriptionStatus.Expired);
        _lifecycle.Apply = FailToApplyAsync;

        // Act
        await ProvisionAsync();
        var open = await LoadJobAsync();

        _lifecycle.Apply = ApplyAsync;
        await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Failed, open.Status);
        Assert.Contains("could not be recorded with its subscription", open.LastError);
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        Assert.True(_tenants.Saved[SiteName].IsDisabled());
        await AssertLinkedAsync();
    }

    /// <summary>
    /// Billing suspended the site during an earlier attempt, and the customer paid since, but the site can't be switched on.
    /// Its owner isn't told that it is ready before it is.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSiteCannotBeSwitchedOnAgain_KeepsTheJobOpen_UntilItCan()
    {
        // Arrange
        await SeedAsync("buyer-1", configureSubscription: subscription => subscription.Status = SubscriptionStatus.Paused);
        _lifecycle.OnChanged = () => CurrentSession.CancelAsync();
        await ProvisionAsync();
        await SetSubscriptionStatusAsync(SubscriptionStatus.Active);
        _lifecycle.OnChanged = null;
        _lifecycle.Apply = FailToApplyAsync;

        // Act
        await ProvisionAsync();
        var open = await LoadJobAsync();
        var raisedWhileOpen = _raised.Count;

        _lifecycle.Apply = ApplyAsync;
        await ProvisionAsync();

        // Assert
        Assert.Equal((TenantProvisioningStatus.Failed, 0), (open.Status, raisedWhileOpen));
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        Assert.True(_tenants.Saved[SiteName].IsRunning());
        Assert.Equal([SubscribedTenantSetupSucceededEvent.EventName], _raised);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A subscription that already names its site can expire at the moment the site is recorded. The expiry leaves the site
    /// alone, because its job isn't recorded yet, so the two must not both be saved.
    /// </summary>
    [Fact]
    public async Task RecordingASiteItsSubscriptionAlreadyNames_ConflictsWithAnotherChangeOfTheSubscription()
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(TenantProvisioningStatus.Failed, SubscriptionStatus.Active, subscription => subscription.Entitlements.Add(CreateEntitlement(JobId, _tenants.Saved[SiteName].TenantId)));

        await using var expiry = _store.CreateSession();
        var subscriptions = CreateSubscriptionStore(expiry);
        var expiring = await subscriptions.FindByIdAsync("sub-1", TestContext.Current.CancellationToken);

        // Act
        var status = await ProvisionAsync();

        expiring.Status = SubscriptionStatus.Expired;
        await subscriptions.UpdateAsync(expiring, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        await Assert.ThrowsAsync<ConcurrencyException>(() => expiry.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Something the setup called timed out, which .NET reports as a cancellation although nobody canceled the attempt. The
    /// error was lost: the job stayed "being created", and was never abandoned however often it happened.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSetupTimesOut_RecordsTheError()
    {
        // Arrange
        await SeedAsync("buyer-1");
        _setup.DuringSetup = () => throw new TaskCanceledException("The request timed out.");

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Failed, status);
        Assert.Equal("The request timed out.", (await LoadJobAsync()).LastError);
    }

    /// <summary>
    /// The store shuts down while a site is set up. The site exists once its setup returns, so it is still recorded, and
    /// suspended or announced as its subscription asks.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.Paused)]
    public async Task ProvisionAsync_WhenTheStoreStopsDuringTheSetup_RecordsTheSite(SubscriptionStatus subscriptionStatus)
    {
        // Arrange
        using var stopping = new CancellationTokenSource();
        _stopping = stopping.Token;
        await SeedAsync("buyer-1", configureSubscription: subscription => subscription.Status = subscriptionStatus);
        _setup.AfterSetup = stopping.Cancel;

        // Act
        var status = await ProvisionAsync();

        // Assert
        var runs = subscriptionStatus == SubscriptionStatus.Active;

        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal(runs, _tenants.Saved[SiteName].IsRunning());
        Assert.Equal(runs ? [SubscribedTenantSetupSucceededEvent.EventName] : [], _raised);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A site is recorded and suspended at once when its subscription isn't current, whatever the reason. Its owner isn't sent
    /// to a site that is off, but told once it is on: when the customer pays before the subscription ends.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Paused)]
    [InlineData(SubscriptionStatus.PastDue)]
    [InlineData(SubscriptionStatus.Expired)]
    public async Task ASiteThatIsOnlyRecordedToBeSuspended_IsNotAnnounced(SubscriptionStatus subscriptionStatus)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId);
        await SeedStuckAsync(TenantProvisioningStatus.Failed, subscriptionStatus, subscription => subscription.GraceEndsUtc = _now.AddDays(-1));

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.True(_tenants.Saved[SiteName].IsDisabled());
        Assert.Empty(_raised);

        // Act: the sweep looks again while the site is off, and once the customer has paid.
        await ProvisionAsync();
        var toldWhileOff = _raised.Count;
        await PayAsync();
        await ProvisionAsync();
        await ProvisionAsync();

        // Assert
        Assert.Equal(0, toldWhileOff);
        Assert.True(_tenants.Saved[SiteName].IsRunning());
        Assert.Equal(subscriptionStatus == SubscriptionStatus.Expired ? [] : [SubscribedTenantSetupSucceededEvent.EventName], _raised);
        Assert.Empty(await GetDueJobsAsync(_now.AddDays(1)));
    }

    /// <summary>
    /// The customer paid, but billing couldn't switch the site on, which is only logged. Its owner is told once it is on.
    /// </summary>
    [Fact]
    public async Task ASuspendedSiteThatStaysOffAfterThePayment_IsAnnouncedOnceItIsOn()
    {
        // Arrange
        await SeedAsync("buyer-1", configureSubscription: subscription => subscription.Status = SubscriptionStatus.Paused);
        await ProvisionAsync();
        _lifecycle.Apply = _ => Task.CompletedTask;
        await PayAsync();

        // Act
        await ProvisionAsync();
        var toldWhileOff = _raised.Count;
        Assert.True(_shellHost.TryGetSettings(SiteName, out var site));
        await _shellHost.UpdateShellSettingsAsync(site.AsRunning());
        await ProvisionAsync();
        await ProvisionAsync();

        // Assert
        Assert.Equal(0, toldWhileOff);
        Assert.Equal([SubscribedTenantSetupSucceededEvent.EventName], _raised);
    }

    /// <summary>
    /// Staff removed a suspended site, and its name may have been sold again since. The owner of the removed site isn't sent
    /// there, and the sweep stops looking at the job.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("job-of-another-buyer")]
    public async Task ASuspendedSiteThatIsGone_IsNeverAnnounced(string soldAgainTo)
    {
        // Arrange
        await SeedAsync("buyer-1", configureSubscription: subscription => subscription.Status = SubscriptionStatus.Paused);
        await ProvisionAsync();
        await RemoveSiteAsync();

        if (soldAgainTo is not null)
        {
            await AddTenantAsync(savedBy: soldAgainTo, setUpBy: soldAgainTo);
        }

        await SetSubscriptionStatusAsync(SubscriptionStatus.Active);

        // Act
        await ProvisionAsync();

        // Assert
        Assert.Empty(_raised);
        Assert.Empty(await GetDueJobsAsync(_now.AddDays(1)));
    }

    /// <summary>
    /// Many finished jobs are due only for their workflow event. A site somebody just paid for doesn't wait for them.
    /// </summary>
    [Fact]
    public async Task TheSweep_BuildsAPaidSiteFirst_WhenManyFinishedJobsAreDue()
    {
        // Arrange
        await using (var session = _store.CreateSession())
        {
            var jobs = CreateJobStore(session);

            for (var index = 0; index < 10; index++)
            {
                await jobs.CreateAsync(new TenantProvisioningJob { ItemId = "finished-" + index, TenantName = "finished" + index, Status = TenantProvisioningStatus.Succeeded, NextAttemptUtc = _now, CreatedUtc = _now.AddDays(-1) }, TestContext.Current.CancellationToken);
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await SeedAsync("buyer-1");

        var shellHost = new Mock<IShellHost>();
        await using var services = CreateServices(shellHost.Object);
        var shell = CreateShell(services);
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(shell));

        // Act: one run.
        await new ShellScope(shell).UsingAsync(
            scope => new TenantProvisioningBackgroundTask(NullLogger<TenantProvisioningBackgroundTask>.Instance).DoWorkAsync(scope.ServiceProvider, TestContext.Current.CancellationToken),
            activateShell: false);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        Assert.Empty(await GetDueJobsAsync(_now));
    }

    /// <summary>
    /// The subscription of a suspended site ends before the customer pays. Nobody is told of the site any more, and the sweep
    /// stops looking at its job.
    /// </summary>
    [Fact]
    public async Task ASuspendedSiteWhoseSubscriptionEnds_IsNotLookedAtAnyMore()
    {
        // Arrange
        await SeedAsync("buyer-1", configureSubscription: subscription => subscription.Status = SubscriptionStatus.Paused);
        await ProvisionAsync();
        var dueWhilePaused = await GetDueJobsAsync(_now.AddDays(1));
        await SetSubscriptionStatusAsync(SubscriptionStatus.Expired);

        // Act
        await ProvisionAsync();

        // Assert
        Assert.Single(dueWhilePaused);
        Assert.Empty(_raised);
        Assert.Empty(await GetDueJobsAsync(_now.AddDays(1)));
    }

    /// <summary>
    /// Billing disables the site, and an error right after that keeps it from noting so. A job that is closed then would leave
    /// a site that stays off for good, also once the customer pays, so it isn't.
    /// </summary>
    [Fact]
    public async Task ASiteBillingDisabledWithoutNotingIt_IsNeverClosedAsASiteThatStaysOff()
    {
        // Arrange
        await SeedAsync("buyer-1", configureSubscription: subscription => subscription.Status = SubscriptionStatus.Paused);
        _shellHost.ReloadingAsync += FailToReloadDisabledAsync;

        // Act
        var status = await ProvisionAsync();
        _shellHost.ReloadingAsync -= FailToReloadDisabledAsync;
        await PayAsync();

        // Assert
        Assert.True(status != TenantProvisioningStatus.Succeeded || _tenants.Saved[SiteName].IsRunning(), "The job is closed, and its paid site stays off.");

        Task FailToReloadDisabledAsync(string name)
            => _tenants.Saved[name].IsDisabled() ? throw new InvalidOperationException("The tenant could not be loaded.") : Task.CompletedTask;
    }

    /// <summary>
    /// A site was off when its job was given up, and its subscription ended later. Staff who switch it on want it on: the
    /// hourly look doesn't have it suspended again.
    /// </summary>
    [Fact]
    public async Task ASiteStaffSwitchOnAfterItsSubscriptionEnded_StaysOn()
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId, configure: tenant => tenant.AsDisabled());
        await SeedStuckAsync(TenantProvisioningStatus.Failed, SubscriptionStatus.Active);

        for (var attempt = 2; attempt <= 5; attempt++)
        {
            await ProvisionAsync();
        }

        await SetSubscriptionStatusAsync(SubscriptionStatus.Expired);
        Assert.True(_shellHost.TryGetSettings(SiteName, out var site));
        await _shellHost.UpdateShellSettingsAsync(site.AsRunning());

        // Act
        var queued = await QueueUnrecordedAsync();
        await ProvisionAsync();

        // Assert
        Assert.Contains("it is disabled", (await LoadJobAsync()).LastError);
        Assert.Equal(0, queued);
        Assert.True(_tenants.Saved[SiteName].IsRunning());
    }

    /// <summary>
    /// A job was given up because its subscription had ended while its own site was off. The customer pays again and staff
    /// switch the site on: the hourly look has it recorded, so billing can suspend it the next time.
    /// </summary>
    [Fact]
    public async Task ASiteGivenUpWithItsSubscription_IsRecordedOnceBothAreBack()
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId, configure: tenant => tenant.AsDisabled());
        await SeedStuckAsync(TenantProvisioningStatus.Failed, SubscriptionStatus.Expired);
        await ProvisionAsync();
        await PayAsync();
        var queuedWhileOff = await QueueUnrecordedAsync();
        Assert.True(_shellHost.TryGetSettings(SiteName, out var site));
        await _shellHost.UpdateShellSettingsAsync(site.AsRunning());

        // Act
        var queued = await QueueUnrecordedAsync();
        await ProvisionAsync();

        // Assert
        Assert.Equal((0, 1), (queuedWhileOff, queued));
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        Assert.True(_tenants.Saved[SiteName].IsRunning());
        await AssertLinkedAsync();
    }

    /// <summary>
    /// Staff mark a job as created whose site a person disabled. Billing doesn't switch such a site on, whatever the customer
    /// pays, so staff are told.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.Expired)]
    public async Task MarkingAJobAsCreated_WhenItsSiteIsDisabled_SaysSo(SubscriptionStatus subscriptionStatus)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId, configure: tenant => tenant.AsDisabled());
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, subscriptionStatus);

        // Act
        var link = await MarkAsCreatedAsync();

        // Assert
        Assert.Equal(HandMadeSiteLink.SiteDisabled, link);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// Staff mark a job as created whose subscription ended, and the site can't be suspended. They are told, since nothing
    /// tries it again.
    /// </summary>
    [Fact]
    public async Task MarkingAJobAsCreated_WhenItsSiteCannotBeSuspended_SaysSo()
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Expired);
        _lifecycle.Apply = FailToApplyAsync;

        // Act
        var link = await MarkAsCreatedAsync();

        // Assert
        Assert.Equal(HandMadeSiteLink.StateNotChanged, link);
        Assert.True(_tenants.Saved[SiteName].IsRunning());
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A subscription can end while its site is set up, which takes a while: the site is recorded to be suspended, and nobody
    /// is told that it is ready.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSubscriptionEndsDuringTheSetup_TellsNobodyThatTheSiteIsReady()
    {
        // Arrange
        await SeedAsync("buyer-1");
        _setup.DuringSetup = () => SetSubscriptionStatusAsync(SubscriptionStatus.Expired);

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Single(_lifecycle.Contexts);
        Assert.Empty(_raised);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// A late payment can restore an ended subscription while its site is being recorded. The site runs on, so its owner is
    /// told, which no later attempt would do.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSubscriptionIsRestoredWhileTheSiteIsRecorded_TellsThatTheSiteIsReady()
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId);
        await SeedStuckAsync(TenantProvisioningStatus.Failed, SubscriptionStatus.Expired);
        _lifecycle.OnChanged = async () =>
        {
            _lifecycle.OnChanged = null;
            await CurrentSession.CancelAsync();
            await SetSubscriptionStatusAsync(SubscriptionStatus.Active);
        };

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal([SubscribedTenantSetupSucceededEvent.EventName], _raised);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// When that never works the job is abandoned after five tries, and staff are told once: the hourly look for such sites
    /// doesn't queue it again. They mark it as created, which links the site to its subscription.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSiteCanNeverBeLinked_LeavesTheJobToStaff()
    {
        // Arrange
        await SeedAsync("buyer-1", job => job.AttemptCount = 4, subscription => subscription.Status = SubscriptionStatus.Paused);
        _lifecycle.OnChanged = () => CurrentSession.CancelAsync();

        // Act
        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Empty(_raised);
            await ProvisionAsync();
        }

        // Assert
        var job = await LoadJobAsync();

        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
        Assert.StartsWith("The site was created", job.LastError);
        Assert.Null(job.ProtectedAdminPassword);
        Assert.Equal([SubscribedTenantFailedSetupEvent.EventName], _raised);

        // Act: the next look, and then staff once the database works again.
        var queued = await QueueUnrecordedAsync();

        _lifecycle.OnChanged = null;
        var link = await MarkAsCreatedAsync();

        // Assert
        Assert.Equal(0, queued);
        Assert.Equal(HandMadeSiteLink.Linked, link);
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        Assert.Equal(1, _setup.Runs);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// The job is given up, and only what followed its save fails. Nothing would tell staff later.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheScopeFailsAfterTheJobWasAbandoned_StillTellsStaff()
    {
        // Arrange
        await SeedAsync("buyer-1", job => job.AttemptCount = 4, subscription => subscription.Status = SubscriptionStatus.Paused);
        _lifecycle.OnChanged = () => CurrentSession.CancelAsync();

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await ProvisionAsync();
        }

        var failed = false;
        _onScope = () => ShellScope.RegisterBeforeDispose(async _ =>
        {
            if (!failed && (await LoadJobAsync()).Status == TenantProvisioningStatus.Abandoned)
            {
                failed = true;

                throw new InvalidOperationException("The connection was closed.");
            }
        });

        // Act
        var status = await ProvisionAsync();

        // Assert
        Assert.True(failed);
        Assert.Equal(TenantProvisioningStatus.Abandoned, status);
        Assert.Equal([SubscribedTenantFailedSetupEvent.EventName], _raised);
    }

    /// <summary>
    /// Workflows are told of an outcome after it was saved, and the process can stop in between. The job is saved as still to
    /// be told of, so the sweep finds it, also when it is the sweep that tells.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProvisionAsync_WhileWorkflowsAreTold_KeepsTheJobDue(bool bySweep)
    {
        // Arrange
        if (bySweep)
        {
            await AddTenantAsync(savedBy: JobId, setUpBy: JobId);
        }

        await SeedAsync("buyer-1", job =>
        {
            job.Status = bySweep ? TenantProvisioningStatus.Succeeded : job.Status;
            job.NextAttemptUtc = bySweep ? _now : null;
        });
        IReadOnlyList<TenantProvisioningJob> dueMeanwhile = [];
        _onRaised = async () => dueMeanwhile = await GetDueJobsAsync(_now.AddMinutes(5));

        // Act
        await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, Assert.Single(dueMeanwhile).Status);
        Assert.Empty(await GetDueJobsAsync(_now.AddDays(1)));
    }

    /// <summary>
    /// The next sweep after such a stop tells workflows, once, and doesn't attempt the job again.
    /// </summary>
    [Theory]
    [InlineData(TenantProvisioningStatus.Succeeded, SubscribedTenantSetupSucceededEvent.EventName)]
    [InlineData(TenantProvisioningStatus.Abandoned, SubscribedTenantFailedSetupEvent.EventName)]
    public async Task AFinishedJobWorkflowsWereNotToldOf_IsToldOnce(TenantProvisioningStatus status, string eventName)
    {
        // Arrange
        if (status == TenantProvisioningStatus.Succeeded)
        {
            await AddTenantAsync(savedBy: JobId, setUpBy: JobId);
        }

        await SeedAsync("buyer-1", job =>
        {
            job.Status = status;
            job.AttemptCount = 5;
            job.LastError = status == TenantProvisioningStatus.Abandoned ? "The recipe failed." : null;
            job.NextAttemptUtc = _now;
        });

        // Act
        var early = await GetDueJobsAsync(_now.AddMinutes(-1));
        var due = await GetDueJobsAsync(_now);
        var outcome = await ProvisionAsync();
        await ProvisionAsync();

        // Assert
        Assert.Empty(early);
        Assert.Single(due);
        Assert.Equal(status, outcome);
        Assert.Equal([eventName], _raised);
        Assert.Equal(0, _setup.Runs);
        Assert.Equal((5, null), ((await LoadJobAsync()).AttemptCount, (await LoadJobAsync()).NextAttemptUtc));
        Assert.Empty(await GetDueJobsAsync(_now.AddDays(1)));
    }

    /// <summary>
    /// Billing suspended the site and nothing could be saved at all. The next attempt still knows billing's disable from a
    /// person's by its version, records the site, and has it switched on again when the subscription is current by then.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Paused)]
    [InlineData(SubscriptionStatus.Active)]
    public async Task ASiteBillingSuspendedWhileNothingCouldBeSaved_IsRecordedByTheNextAttempt(SubscriptionStatus statusByThen)
    {
        // Arrange
        await SeedAsync("buyer-1", configureSubscription: subscription => subscription.Status = SubscriptionStatus.Paused);
        _lifecycle.OnChanged = () => CurrentSession.CancelAsync();
        await ProvisionAsync();
        await SetSubscriptionStatusAsync(statusByThen);

        // Act
        _lifecycle.OnChanged = null;
        var told = _lifecycle.Contexts.Count;
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal(statusByThen == SubscriptionStatus.Active, _tenants.Saved[SiteName].IsRunning());
        Assert.Equal(told + 1, _lifecycle.Contexts.Count);
        Assert.Equal(statusByThen, _lifecycle.Contexts[^1].Subscription.Status);
        await AssertLinkedAsync();

        // Act: the customer pays, if they hadn't.
        await PayAsync();

        // Assert
        Assert.True(_tenants.Saved[SiteName].IsRunning());
    }

    /// <summary>
    /// Told that the name is in use, staff may have removed the site and retried. The site is created again, and the
    /// subscription, which names the removed one, gets the id of the new one: billing could not suspend it otherwise.
    /// </summary>
    [Fact]
    public async Task ASiteCreatedAgainAfterStaffRemovedTheUnrecordedOne_IsLinkedByItsNewId()
    {
        // Arrange
        await SeedStuckAsync(TenantProvisioningStatus.Failed, SubscriptionStatus.Active, subscription => subscription.Entitlements.Add(CreateEntitlement(JobId, "id-of-the-removed-site")));

        // Act
        await ProvisionAsync();

        // Assert
        Assert.Equal(1, _setup.Runs);
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// The sweep looks through the abandoned jobs once after the site starts. When that fails, or times out, it goes on with
    /// the sites that wait, and looks again on its next run.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSweep_WhenTheAbandonedJobsCannotBeRead_LooksAgainOnItsNextRun(bool timesOut)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Active, subscription => subscription.Entitlements.Add(CreateEntitlement(JobId, _tenants.Saved[SiteName].TenantId)));

        var lookups = 0;
        var shellHost = new Mock<IShellHost>();
        await using var services = CreateServices(shellHost.Object);
        var shell = CreateShell(services);
        shellHost
            .Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>()))
            .ReturnsAsync(() => ++lookups == 1 ? throw (timesOut ? new TaskCanceledException() : new InvalidOperationException("The database doesn't answer.")) : new ShellScope(shell));

        var sweep = new TenantProvisioningBackgroundTask(NullLogger<TenantProvisioningBackgroundTask>.Instance);
        var statuses = new List<TenantProvisioningStatus>();
        var lookupsAfterRun = new List<int>();

        // Act
        for (var run = 0; run < 3; run++)
        {
            await new ShellScope(shell).UsingAsync(
                async scope =>
                {
                    await sweep.DoWorkAsync(scope.ServiceProvider, TestContext.Current.CancellationToken);
                    await CurrentSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                },
                activateShell: false);

            statuses.Add((await LoadJobAsync()).Status);
            lookupsAfterRun.Add(lookups);
        }

        // Assert
        Assert.Equal([TenantProvisioningStatus.Abandoned, TenantProvisioningStatus.Succeeded, TenantProvisioningStatus.Succeeded], statuses);
        Assert.Equal(lookupsAfterRun[1], lookupsAfterRun[2]);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// The abandoned jobs are read in batches, and all of them are looked at.
    /// </summary>
    [Fact]
    public async Task TheLookForUnrecordedSites_ReadsMoreThanOneBatch()
    {
        // Arrange: more abandoned jobs than one batch holds, and the one with a site after them.
        await using (var session = _store.CreateSession())
        {
            var jobs = CreateJobStore(session);

            for (var index = 0; index < 120; index++)
            {
                await jobs.CreateAsync(new TenantProvisioningJob { ItemId = "other-" + index, TenantName = "other" + index, Status = TenantProvisioningStatus.Abandoned, CreatedUtc = _now }, TestContext.Current.CancellationToken);
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await AddTenantAsync(savedBy: JobId, setUpBy: JobId);
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Active);

        // Act
        var queued = await QueueUnrecordedAsync();

        // Assert
        Assert.Equal(1, queued);
        Assert.Equal(TenantProvisioningStatus.Pending, (await LoadJobAsync()).Status);
    }

    /// <summary>
    /// Staff gave the site another address while its job was still abandoned. The customer opens the site where it is now.
    /// </summary>
    [Theory]
    [InlineData("bakery", null, "/bakery")]
    [InlineData(null, "bakery.example", "https://bakery.example")]
    [InlineData("shop", "*.bakery.example,www.bakery.example", "https://www.bakery.example/shop")]
    [InlineData("shop", "*.bakery.example", null)]
    public async Task ASiteThatMovedSinceItWasBought_IsRecordedAtItsAddressOfNow(string prefix, string hosts, string expected)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId, tenant =>
        {
            tenant.RequestUrlPrefix = prefix;
            tenant.RequestUrlHost = hosts;
        });
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Active);

        // Act
        await QueueUnrecordedAsync();
        await ProvisionAsync();

        // Assert
        var job = await LoadJobAsync();

        Assert.Equal((TenantProvisioningStatus.Succeeded, expected), (job.Status, job.SiteUrl));
    }

    /// <summary>
    /// Staff close a job between the moment the look reads which jobs are abandoned and the moment it reads the job. The
    /// address they typed stays.
    /// </summary>
    [Fact]
    public async Task AJobStaffClosedWhileTheLookRuns_StaysClosed()
    {
        // Arrange: the row of the index still says abandoned.
        await AddTenantAsync(savedBy: JobId, setUpBy: JobId);
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Active);
        await MarkAsCreatedAsync();

        await using (var session = _store.CreateSession())
        {
            await CreateJobStore(session).CreateAsync(new TenantProvisioningJob { ItemId = "other", TenantName = "other", Status = TenantProvisioningStatus.Abandoned, CreatedUtc = _now }, TestContext.Current.CancellationToken);
            await session.FlushAsync(TestContext.Current.CancellationToken);

            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await using var command = transaction.Connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """UPDATE "TenantProvisioning_TenantProvisioningJobIndex" SET "Status" = (SELECT "Status" FROM "TenantProvisioning_TenantProvisioningJobIndex" WHERE "ItemId" = 'other')""";
            Assert.Equal(2, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Act
        var queued = await QueueUnrecordedAsync();

        // Assert
        var job = await LoadJobAsync();

        Assert.Equal(0, queued);
        Assert.Equal((TenantProvisioningStatus.Succeeded, "https://store.example/" + SiteName), (job.Status, job.SiteUrl));
    }

    /// <summary>
    /// Staff dealt with an abandoned job in the meantime: they removed its site, or took the site off the subscription. The
    /// job stays as they left it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAbandonedJobWhoseSiteOrEntitlementStaffRemoved_IsNotQueued(bool siteRemoved)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Active, subscription => subscription.Entitlements.Add(CreateEntitlement(JobId, _tenants.Saved[SiteName].TenantId)));
        await (siteRemoved ? RemoveSiteAsync() : RemoveEntitlementAsync());

        // Act
        var queued = await QueueUnrecordedAsync();
        await ProvisionAsync();

        // Assert
        Assert.Equal(0, queued);
        Assert.Equal((TenantProvisioningStatus.Abandoned, 5), ((await LoadJobAsync()).Status, (await LoadJobAsync()).AttemptCount));
        Assert.Equal(0, _setup.Runs);
        Assert.Empty(_raised);
    }

    /// <summary>
    /// The same happens between the look that queues a job and the attempt that would record its site. No site is ever set up
    /// for it, the job ends abandoned again, and staff are told once, not with every look.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AQueuedJobWhoseSiteOrEntitlementIsGoneByThen_IsNeverSetUp_AndStaffAreToldOnce(bool siteRemoved)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Active, subscription => subscription.Entitlements.Add(CreateEntitlement(JobId, _tenants.Saved[SiteName].TenantId)));
        var queued = await QueueUnrecordedAsync();
        await (siteRemoved ? RemoveSiteAsync() : RemoveEntitlementAsync());

        // Act
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await ProvisionAsync();
        }

        var status = (await LoadJobAsync()).Status;
        var queuedAgain = await QueueUnrecordedAsync();
        await ProvisionAsync();

        // Assert
        Assert.Equal((1, TenantProvisioningStatus.Abandoned, 0), (queued, status, queuedAgain));
        Assert.Equal(TenantProvisioningStatus.Abandoned, (await LoadJobAsync()).Status);
        Assert.Equal(0, _setup.Runs);
        Assert.Equal(!siteRemoved, _tenants.Saved.ContainsKey(SiteName));
        Assert.Equal([SubscribedTenantFailedSetupEvent.EventName], _raised);
    }

    /// <summary>
    /// The log tells which jobs were repaired and why, once each, and nothing of the kind for a site that was just created.
    /// </summary>
    [Theory]
    [InlineData(JobId, "the tenant names the job")]
    [InlineData(null, "its subscription names the job")]
    [InlineData("none", null)]
    public async Task ARepairedJob_LeavesOneLineInTheLog_ThatSaysWhatProvedTheSite(string setUpBy, string proof)
    {
        // Arrange
        if (proof is null)
        {
            await SeedAsync("buyer-1");
        }
        else
        {
            await AddTenantAsync(savedBy: JobId, setUpBy);
            await SeedStuckAsync(TenantProvisioningStatus.Failed, SubscriptionStatus.Active, subscription => subscription.Entitlements.Add(CreateEntitlement(JobId, _tenants.Saved[SiteName].TenantId)));
        }

        // Act
        await ProvisionAsync();
        await ProvisionAsync();

        // Assert
        var repairs = _log.Where(line => line.Contains("which already existed", StringComparison.Ordinal)).ToArray();

        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        Assert.Equal(proof is null ? 0 : 1, repairs.Length);
        Assert.All(repairs, line => Assert.Contains($"'{JobId}'", line));
        Assert.All(repairs, line => Assert.Contains(proof, line));
    }

    /// <summary>
    /// An entitlement proves nothing when it names another job, or a tenant that was replaced since: an abandoned job stays
    /// abandoned, and one that is still tried goes to staff.
    /// </summary>
    [Theory]
    [InlineData("job-of-another-buyer", false)]
    [InlineData(JobId, true)]
    [InlineData(null, false)]
    public async Task ASiteItsSubscriptionDoesNotProve_IsNotRecorded(string entitlementJob, bool replaced)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Active, subscription =>
        {
            if (entitlementJob is not null)
            {
                subscription.Entitlements.Add(CreateEntitlement(entitlementJob, replaced ? "id-of-a-removed-site" : _tenants.Saved[SiteName].TenantId));
            }
        });

        // Act
        var queued = await QueueUnrecordedAsync();
        await ProvisionAsync();

        // Assert
        Assert.Equal(0, queued);
        Assert.Equal(TenantProvisioningStatus.Abandoned, (await LoadJobAsync()).Status);
    }

    /// <summary>
    /// A site with nothing to tell whether the job or a person finished it isn't adopted: the job says what to do and is
    /// abandoned after its last attempt, and marking it as created links the site to its subscription.
    /// </summary>
    [Theory]
    [InlineData(TenantProvisioningStatus.Running, "sold-site")]
    [InlineData(TenantProvisioningStatus.Failed, "sold-site")]
    [InlineData(TenantProvisioningStatus.Running, null)]
    public async Task ASiteNothingProvesTheJobFinished_GoesToStaff_WhoLinkItByMarkingTheJobAsCreated(TenantProvisioningStatus status, string featureProfile)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(status, SubscriptionStatus.Active, featureProfile: featureProfile);

        // Act: the attempts that are left.
        for (var attempt = 2; attempt <= 5; attempt++)
        {
            Assert.Empty(_raised);
            await ProvisionAsync();
        }

        var abandoned = await LoadJobAsync();
        var link = await MarkAsCreatedAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Abandoned, abandoned.Status);
        Assert.Equal([SubscribedTenantFailedSetupEvent.EventName], _raised);
        Assert.Null(abandoned.ProtectedAdminPassword);
        Assert.Contains("'Mark as created'", abandoned.LastError);
        Assert.Equal(HandMadeSiteLink.Linked, link);
        Assert.Equal(TenantProvisioningStatus.Succeeded, (await LoadJobAsync()).Status);
        await AssertLinkedAsync();
        Assert.Empty(_lifecycle.Contexts);
    }

    /// <summary>
    /// The subscription ended, and a site is there that the job can't record: a person may have made it, or disabled it. No
    /// attempt can help any more, so the job is given up at once and drops the password. Staff are told of the site that
    /// runs on unpaid, and marking the job as created suspends it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASiteTheJobCannotRecord_WhenItsSubscriptionEnded_IsGivenUpAtOnce(bool disabled)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: disabled ? JobId : null, configure: tenant => _ = disabled ? tenant.AsDisabled() : tenant);
        await SeedStuckAsync(TenantProvisioningStatus.Failed, SubscriptionStatus.Expired);

        // Act
        await ProvisionAsync();

        var abandoned = await LoadJobAsync();

        // Staff switch a disabled site on: the hourly look leaves it alone.
        Assert.True(_shellHost.TryGetSettings(SiteName, out var site));
        await _shellHost.UpdateShellSettingsAsync(site.AsRunning());
        var queued = await QueueUnrecordedAsync();
        await ProvisionAsync();
        var staysOn = _tenants.Saved[SiteName].IsRunning();

        var link = await MarkAsCreatedAsync();

        // Assert
        Assert.Equal((0, true), (queued, staysOn));
        Assert.Equal(TenantProvisioningStatus.Abandoned, abandoned.Status);
        Assert.Contains("has ended", abandoned.LastError);
        Assert.Contains("'Mark as created'", abandoned.LastError);
        Assert.Null(abandoned.ProtectedAdminPassword);
        Assert.Null(abandoned.NextAttemptUtc);
        Assert.Equal(disabled ? [] : [SubscribedTenantFailedSetupEvent.EventName], _raised);
        Assert.Equal(HandMadeSiteLink.Linked, link);
        Assert.Single(_lifecycle.Contexts);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// Staff may have closed the job before the upgrade, for a site whose subscription had ended. The entitlement is there
    /// already, but it acts only from now on.
    /// </summary>
    [Fact]
    public async Task MarkingAStuckJobAsCreated_WhenItsSubscriptionEnded_SuspendsTheSite()
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Expired, subscription => subscription.Entitlements.Add(CreateEntitlement(JobId, _tenants.Saved[SiteName].TenantId)));

        // Act
        var link = await MarkAsCreatedAsync();

        // Assert
        Assert.Equal(HandMadeSiteLink.Linked, link);
        Assert.Single(_lifecycle.Contexts);
        await AssertLinkedAsync();
    }

    /// <summary>
    /// The name was sold before, and that site was removed. The older job is still recorded as created, but the site names the
    /// job that staff close, so it is linked to the subscription of its own buyer and suspended with it. Billing acts for the
    /// newest job of a name, so with a newer one staff are told that the site isn't linked.
    /// </summary>
    [Theory]
    [InlineData(-1, HandMadeSiteLink.Linked)]
    [InlineData(1, HandMadeSiteLink.SiteNotFound)]
    public async Task MarkingAJobAsCreated_WhenItsNameWasSoldTwice_LinksItsSiteOnlyWhenBillingActsOnIt(int months, HandMadeSiteLink expected)
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(TenantProvisioningStatus.Abandoned, SubscriptionStatus.Expired);

        await using (var session = _store.CreateSession())
        {
            await CreateJobStore(session).CreateAsync(new TenantProvisioningJob { ItemId = "other", TenantName = SiteName, Status = TenantProvisioningStatus.Succeeded, CreatedUtc = _now.AddMonths(months) }, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Act
        var link = await MarkAsCreatedAsync();

        // Assert
        Assert.Equal(expected, link);
        Assert.Equal(expected == HandMadeSiteLink.Linked, _tenants.Saved[SiteName].IsDisabled());

        if (expected == HandMadeSiteLink.Linked)
        {
            await AssertLinkedAsync();
        }
        else
        {
            Assert.Empty((await LoadSubscriptionAsync()).Entitlements);
        }
    }

    // The services of a shell scope of the store, each with a session of its own.
    private ServiceProvider CreateServices(IShellHost shellHost)
        => new ServiceCollection()
            .AddLogging()
            .AddSingleton(shellHost)
            .AddSingleton(CreateClock())
            .AddScoped(_ => _store.CreateSession())
            .AddScoped<ITenantProvisioningJobStore>(services =>
            {
                _onScope?.Invoke();

                return CreateJobStore(services.GetRequiredService<ISession>());
            })
            .AddScoped<ITenantProvisioningService>(services => CreateService(services.GetRequiredService<ISession>()))
            .AddScoped(services =>
            {
                var session = services.GetRequiredService<ISession>();

                return CreateFollowUp(session, CreateJobStore(session));
            })
            .BuildServiceProvider();

    /// <summary>
    /// Staff find that the site under the name is not the customer's, such as one somebody tried the setup wizard with. The
    /// job kept the administrator's password, so once they removed it a retry creates the site.
    /// </summary>
    [Fact]
    public async Task ASiteThatIsNotTheCustomers_IsRemovedByStaff_AndARetryCreatesTheSite()
    {
        // Arrange
        await AddTenantAsync(savedBy: JobId, setUpBy: null);
        await SeedStuckAsync(TenantProvisioningStatus.Failed, SubscriptionStatus.Active);
        await ProvisionAsync();

        // Act
        await RemoveSiteAsync();
        var heldMeanwhile = await GetOpenJobsAsync();
        await RetryAsync();
        var status = await ProvisionAsync();

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal(1, _setup.Runs);
        await AssertLinkedAsync();

        // The name was held for this customer while the site was gone, and isn't any more.
        Assert.Equal(JobId, Assert.Single(heldMeanwhile).ItemId);
        Assert.Empty(await GetOpenJobsAsync());
    }

    private async Task<IReadOnlyList<TenantProvisioningJob>> GetOpenJobsAsync()
    {
        await using var session = _store.CreateSession();

        return await CreateJobStore(session).GetOpenAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IReadOnlyList<TenantProvisioningJob>> GetDueJobsAsync(DateTime asOfUtc)
    {
        await using var session = _store.CreateSession();

        return await CreateJobStore(session).GetDueAsync(asOfUtc, TestContext.Current.CancellationToken);
    }

    // Billing's own handler and applier, with the session of the unit of work they are told in.
    private Task ApplyAsync(SubscriptionLifecycleContext context)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IShellHost>(_shellHost)
            .AddSingleton<IShellSettingsManager>(_tenants)
            .AddSingleton(new ShellSettings { Name = ShellSettings.DefaultShellName }.AsRunning())
            .AddSingleton<ITenantProvisioningJobStore>(CreateJobStore(ShellScope.Current is null ? _callersSession : CurrentSession))
            .BuildServiceProvider();

        return new EntitlementSubscriptionLifecycleHandler(
            [ActivatorUtilities.CreateInstance<TenantSubscriptionEntitlementApplier>(services)],
            CreateClock(),
            NullLogger<EntitlementSubscriptionLifecycleHandler>.Instance).ChangedAsync(context);
    }

    // The customer pays: the subscription is current again, and billing is told.
    private async Task PayAsync()
    {
        await SetSubscriptionStatusAsync(SubscriptionStatus.Active);

        await using var session = _store.CreateSession();
        _callersSession = session;
        var subscription = await CreateSubscriptionStore(session).FindByIdAsync("sub-1", TestContext.Current.CancellationToken);

        await _lifecycle.ChangedAsync(new SubscriptionLifecycleContext(subscription, SubscriptionStatus.Paused));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task RemoveSiteAsync()
    {
        Assert.True(_shellHost.TryGetSettings(SiteName, out var site));

        await _tenants.RemoveSettingsAsync(site);
        await _shellHost.RemoveShellSettingsAsync(site.AsDisabled());
    }

    private async Task RemoveEntitlementAsync()
    {
        await using var session = _store.CreateSession();
        var subscriptions = CreateSubscriptionStore(session);
        var subscription = await subscriptions.FindByIdAsync("sub-1", TestContext.Current.CancellationToken);

        subscription.Entitlements.Clear();
        await subscriptions.UpdateAsync(subscription, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // What is left when billing can't save the tenant: it changed the one held in memory, and the error is only logged.
    private Task FailToApplyAsync(SubscriptionLifecycleContext context)
    {
        Assert.True(_shellHost.TryGetSettings(SiteName, out var site));

        _ = context.Subscription.IsCurrent(_now) ? site.AsRunning() : site.AsDisabled();

        return Task.CompletedTask;
    }

    private async Task SetSubscriptionStatusAsync(SubscriptionStatus status)
    {
        await using var session = _store.CreateSession();
        var subscriptions = CreateSubscriptionStore(session);
        var subscription = await subscriptions.FindByIdAsync("sub-1", TestContext.Current.CancellationToken);

        subscription.Status = status;
        await subscriptions.UpdateAsync(subscription, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // What the 'Retry now' button does before it runs the job.
    private async Task RetryAsync()
    {
        await using var session = _store.CreateSession();
        var jobs = CreateJobStore(session);
        var job = await jobs.FindByIdAsync(JobId, TestContext.Current.CancellationToken);

        Assert.True(TenantProvisioningJobActions.CanRetry(job));

        TenantProvisioningJobActions.PrepareRetry(job);
        await jobs.UpdateAsync(job, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // The job and the subscription of a site whose job could not be saved.
    private Task SeedStuckAsync(TenantProvisioningStatus status, SubscriptionStatus subscriptionStatus, Action<Subscription> configureSubscription = null, string featureProfile = "sold-site")
        => SeedAsync(
            "buyer-1",
            job =>
            {
                job.Status = status;
                job.AttemptCount = status == TenantProvisioningStatus.Abandoned ? 5 : 1;
                job.FeatureProfile = featureProfile;
                job.LastError = status == TenantProvisioningStatus.Running ? null : $"The site name '{SiteName}' is already in use.";
                job.ProtectedAdminPassword = status == TenantProvisioningStatus.Abandoned ? null : job.ProtectedAdminPassword;
            },
            subscription =>
            {
                subscription.Status = subscriptionStatus;
                subscription.CurrentPeriodEndUtc = subscriptionStatus == SubscriptionStatus.Active ? _now.AddMonths(1) : _now.AddDays(-1);
                configureSubscription?.Invoke(subscription);
            });

    private static SubscriptionEntitlement CreateEntitlement(string jobId, string tenantId)
        => new()
        {
            Kind = SubscriptionConstants.EntitlementKinds.Tenant,
            Value = SiteName,
            Data = new Dictionary<string, string>
            {
                [SubscriptionConstants.EntitlementData.ProvisioningJobId] = jobId,
                [SubscriptionConstants.EntitlementData.TenantId] = tenantId,
            },
        };

    // What the sweep does first, once after the site starts, in a session of its own.
    private async Task<int> QueueUnrecordedAsync()
    {
        await using var session = _store.CreateSession();
        var jobs = CreateJobStore(session);

        return await UnrecordedSites.QueueAbandonedAsync(session, jobs, CreateFollowUp(session, jobs), TestContext.Current.CancellationToken);
    }

    // A tenant of the site's name that is set up, saved and finished by the given jobs.
    private async Task AddTenantAsync(string savedBy, string setUpBy, Action<ShellSettings> configure = null)
    {
        var tenant = new ShellSettings { Name = SiteName, RequestUrlPrefix = SiteName }.AsRunning();
        tenant[SubscriptionConstants.ProvisioningJobSetting] = savedBy;
        tenant[SubscriptionConstants.SetUpByJobSetting] = setUpBy;
        configure?.Invoke(tenant);

        await _shellHost.UpdateShellSettingsAsync(tenant);
    }

    // What the 'Mark as created' button does.
    private async Task<HandMadeSiteLink> MarkAsCreatedAsync()
    {
        await using var session = _store.CreateSession();
        _callersSession = session;
        var jobs = CreateJobStore(session);
        var job = await jobs.FindByIdAsync(JobId, TestContext.Current.CancellationToken);

        Assert.True(TenantProvisioningJobActions.CanMarkCreated(job));

        TenantProvisioningJobActions.MarkCreated(job, "https://store.example/" + SiteName, _now);

        return await CreateFollowUp(session, jobs).SaveHandMadeSiteAsync(job, "store.example", session, TestContext.Current.CancellationToken);
    }

    private async Task SeedAsync(string ownerId, Action<TenantProvisioningJob> configure = null, Action<Subscription> configureSubscription = null)
    {
        var job = new TenantProvisioningJob
        {
            ItemId = JobId,
            OwnerId = ownerId,
            TenantName = SiteName,
            TenantTitle = "Bluebird Bakery",
            Prefix = SiteName,
            AdminUsername = "owner",
            AdminEmail = "owner@example.com",
            ProtectedAdminPassword = _protection
                .CreateProtector(SubscriptionConstants.ProtectorPurposes.TenantOnboardingStep)
                .Protect("Password!1"),
            RecipeName = "Blog",
            FeatureProfile = "sold-site",
            CheckoutSessionId = "session-1",
            SubscriptionId = "sub-1",
            Status = TenantProvisioningStatus.Pending,
            CreatedUtc = _now,
        };
        var subscription = new Subscription
        {
            ItemId = "sub-1",
            OwnerId = ownerId,
            CheckoutSessionId = "session-1",
            Status = SubscriptionStatus.Active,
            CurrentPeriodEndUtc = _now.AddMonths(1),
        };

        configure?.Invoke(job);
        configureSubscription?.Invoke(subscription);

        await using var session = _store.CreateSession();
        await CreateJobStore(session).CreateAsync(job, TestContext.Current.CancellationToken);
        await CreateSubscriptionStore(session).CreateAsync(subscription, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // One attempt in a shell scope of its own, whose session is committed at its end.
    private Task<TenantProvisioningStatus> ProvisionAsync()
        => ProvisionAsync(before: null);

    private async Task<TenantProvisioningStatus> ProvisionAsync(Func<Task> before)
    {
        var shellHost = new Mock<IShellHost>();
        await using var services = CreateServices(shellHost.Object);
        var shell = CreateShell(services);
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(shell));

        var status = default(TenantProvisioningStatus);

        await new ShellScope(shell).UsingAsync(
            async scope =>
            {
                if (before is not null)
                {
                    await before();
                }

                status = await scope.ServiceProvider.GetRequiredService<ITenantProvisioningService>().ProvisionAsync(JobId, _stopping);
                await CurrentSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            },
            activateShell: false);

        return status;
    }

    // The session of the scope the code under test runs in at that moment.
    private static ISession CurrentSession
        => ShellScope.Services.GetRequiredService<ISession>();

    private static ShellContext CreateShell(IServiceProvider services)
        => new() { Settings = new ShellSettings { Name = ShellSettings.DefaultShellName }.AsRunning(), ServiceProvider = services, IsActivated = true };

    private async Task<TenantProvisioningJob> LoadJobAsync()
    {
        await using var session = _store.CreateSession();

        return await CreateJobStore(session).FindByIdAsync(JobId, TestContext.Current.CancellationToken);
    }

    private async Task<Subscription> LoadSubscriptionAsync()
    {
        await using var session = _store.CreateSession();

        return await CreateSubscriptionStore(session).FindByIdAsync("sub-1", TestContext.Current.CancellationToken);
    }

    private async Task AssertLinkedAsync()
    {
        var entitlement = Assert.Single((await LoadSubscriptionAsync()).Entitlements);

        Assert.Equal(SubscriptionConstants.EntitlementKinds.Tenant, entitlement.Kind);
        Assert.Equal(SiteName, entitlement.Value);
        Assert.Equal(JobId, entitlement.Data[SubscriptionConstants.EntitlementData.ProvisioningJobId]);
        Assert.Equal(_tenants.Saved[SiteName].TenantId, entitlement.Data[SubscriptionConstants.EntitlementData.TenantId]);
    }

    private TenantProvisioningService CreateService(ISession session)
    {
        var clock = CreateClock();
        var jobs = CreateJobStore(session);
        var siteService = SiteServiceFactory.Create(new SubscriptionOnboardingSettings { AllowPrefixOnStoreHost = true });

        return new TenantProvisioningService(
            jobs,
            siteService,
            _shellHost,
            _tenants,
            _setup,
            _protection,
            new LocalLock(NullLogger<LocalLock>.Instance),
            SecretServices.Create(_protection),
            session,
            clock,
            new RecordingLogger(_log),
            new TenantPurchaseRulesProvider(siteService, _shellHost, new HttpContextAccessor(), Options.Create(new AdminOptions()), new SoldSiteProfiles(), CreateCheckouts(), StoreRoutes.Create(), jobs),
            CreateFollowUp(session, jobs));
    }

    private TenantProvisioningFollowUp CreateFollowUp(ISession session, TenantProvisioningJobStore jobs)
        => new(
            new SubscriptionManager(CreateSubscriptionStore(session), [], NullLogger<CatalogManager<Subscription>>.Instance),
            jobs,
            _shellHost,
            _tenants,
            CreateClock(),
            [_lifecycle],
            [CreateWorkflows()],
            NullLogger<TenantProvisioningFollowUp>.Instance);

    // Keeps which events were raised to workflows.
    private IWorkflowManager CreateWorkflows()
    {
        var workflows = new Mock<IWorkflowManager>();
        workflows
            .Setup(manager => manager.TriggerEventAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns(async (string name, IDictionary<string, object> _, string _, bool _, bool _) =>
            {
                _raised.Add(name);

                if (_onRaised is not null)
                {
                    await _onRaised();
                }

                return [];
            });

        return workflows.Object;
    }

    private static TenantProvisioningJobStore CreateJobStore(ISession session)
        => new(session, CreateClock());

    private static SubscriptionStore CreateSubscriptionStore(ISession session)
        => new(session, CreateClock());

    private static IClock CreateClock()
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(_now);
        clock.Setup(value => value.GetSystemTimeZone()).Returns(new Clock().GetSystemTimeZone());

        return clock.Object;
    }

    private static ICheckoutSessionStore CreateCheckouts()
    {
        var checkout = new CheckoutSession { SessionId = "session-1" };
        var step = new CheckoutFlowStep { Key = SubscriptionConstants.StepKey.TenantProvisioning };
        step.Data["RecipeName"] = "Blog";
        step.Data["FeatureProfile"] = "sold-site";
        checkout.Steps.Add(step);

        var store = new Mock<ICheckoutSessionStore>();
        store.Setup(value => value.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        return store.Object;
    }

    /// <summary>
    /// Finishes a tenant as Orchard Core's setup does: it saves a copy of the settings it was given as running once the
    /// site is complete, and reloads the tenant from storage when the setup reports an error or throws.
    /// </summary>
    private sealed class OrchardLikeSetupService : ISetupService
    {
        private readonly IShellHost _shellHost;

        public OrchardLikeSetupService(IShellHost shellHost)
        {
            _shellHost = shellHost;
        }

        public string Error { get; set; }

        public Func<Task> DuringSetup { get; set; }

        public Action AfterSetup { get; set; }

        public int Runs { get; private set; }

        public Task<IEnumerable<RecipeDescriptor>> GetSetupRecipesAsync()
            => Task.FromResult<IEnumerable<RecipeDescriptor>>([new RecipeDescriptor { Name = "Blog" }]);

        public async Task<string> SetupAsync(SetupContext context)
        {
            Runs++;
            context.ShellSettings.AsInitializing();

            if (DuringSetup is not null)
            {
                await DuringSetup();
            }

            if (Error is not null)
            {
                context.Errors["setup"] = Error;
                context.ShellSettings.AsUninitialized();
                await _shellHost.ReloadShellContextAsync(context.ShellSettings, eventSource: false);

                return string.Empty;
            }

            await _shellHost.UpdateShellSettingsAsync(new ShellSettings(context.ShellSettings).AsRunning());
            AfterSetup?.Invoke();

            return string.Empty;
        }
    }

    private sealed class RecordingLifecycleHandler : SubscriptionLifecycleHandlerBase
    {
        public List<SubscriptionLifecycleContext> Contexts { get; } = [];

        // Brings the site to what the subscription asks.
        public Func<SubscriptionLifecycleContext, Task> Apply { get; set; }

        public Func<Task> OnChanged { get; set; }

        public override async Task ChangedAsync(SubscriptionLifecycleContext context)
        {
            Contexts.Add(context);

            await Apply(context);

            if (OnChanged is not null)
            {
                await OnChanged();
            }
        }
    }

    private sealed class RecordingLogger(List<string> lines) : ILogger<TenantProvisioningService>
    {
        public IDisposable BeginScope<TState>(TState state)
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => lines.Add(formatter(state, exception));
    }

    private sealed class SoldSiteProfiles : ITenantFeatureProfileCatalog
    {
        public Task<IReadOnlyCollection<string>> GetProfileIdsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyCollection<string>>(["sold-site"]);
    }
}
