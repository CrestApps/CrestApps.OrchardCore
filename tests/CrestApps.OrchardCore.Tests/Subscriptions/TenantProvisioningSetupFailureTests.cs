using CrestApps.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Admin;
using OrchardCore.Data;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using OrchardCore.Setup.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// H1 (final security review): a site setup that fails must not leave Orchard's setup wizard answering for the store's
/// own root URL. These tests run Orchard Core's real <see cref="ShellHost"/>, <see cref="RunningShellTable"/> and
/// <see cref="SetupService"/>, because the defect lives in how they treat a tenant that was never saved: Orchard's
/// setup reloads the tenant from storage when it reports an error, and a tenant that was never saved reloads as an
/// uninitialized tenant with no host and no prefix, which then matches every request the store gets.
/// </summary>
public sealed class TenantProvisioningSetupFailureTests
{
    private static readonly DateTime _now = new(2024, 8, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly EphemeralDataProtectionProvider _protection = new();

    /// <summary>
    /// After a failed setup, the store's root URL is still the store's, and the sold site's leftover tenant answers only
    /// on its own prefix.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenSetupFails_LeavesTheStoreRootOnTheDefaultTenant()
    {
        var harness = await Harness.CreateAsync();

        var status = await harness.Service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.Equal(TenantProvisioningStatus.Failed, status);
        Assert.Equal(ShellSettings.DefaultShellName, harness.Table.Match(new HostString("store.example"), "/")?.Name);
        Assert.Equal(ShellSettings.DefaultShellName, harness.Table.Match(new HostString("store.example"), "/account")?.Name);
        Assert.Equal("qasite1", harness.Table.Match(new HostString("store.example"), "/qasite1")?.Name);
    }

    /// <summary>
    /// The leftover tenant is saved with a secret, so Orchard's setup wizard on its prefix asks for a token nobody but the
    /// host has, and with the plan's recipe.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenSetupFails_LeavesASavedTenantWithASecretAndThePlansRecipe()
    {
        var harness = await Harness.CreateAsync();

        await harness.Service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.True(harness.Settings.Saved.TryGetValue("qasite1", out var saved));
        Assert.True(saved.IsUninitialized());
        Assert.Equal("qasite1", saved.RequestUrlPrefix);
        Assert.False(string.IsNullOrWhiteSpace(saved["Secret"]));
        Assert.Equal("Blog", saved["RecipeName"]);
        Assert.Equal("sold-tenant", saved["FeatureProfile"]);
    }

    /// <summary>
    /// Issue 1808: the mark that this job's own setup finished the site is only kept by a setup that did. The host can
    /// finish this leftover in the setup wizard, and a retry must not take that site for the job's.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenSetupFails_LeavesNoMarkThatTheJobFinishedTheSite()
    {
        // Arrange
        var harness = await Harness.CreateAsync();
        harness.HttpContextAccessor.HttpContext = new DefaultHttpContext();

        // Act
        await harness.Service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantState.Initializing, harness.RegisteredStateDuringSetup);
        Assert.Equal("job-1", harness.MarkDuringSetup);
        Assert.Null(harness.Settings.Saved["qasite1"][SubscriptionConstants.SetUpByJobSetting]);
        Assert.True(harness.ShellHost.TryGetSettings("qasite1", out var registered));
        Assert.Null(registered[SubscriptionConstants.SetUpByJobSetting]);
    }

    /// <summary>
    /// Selling-sites Mild (fix verification): setup ran on the provisioning service's own copy of the settings, which the
    /// shell host does not hold. Orchard marks the settings it is given as initializing, so the registered tenant stayed
    /// uninitialized while setup ran, and an early request to the new site built a setup shell instead of being answered
    /// "service unavailable". Setup now runs on the settings the shell host holds, as the tenant hierarchy's does.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_RunsSetupOnTheTenantTheShellHostHolds()
    {
        var harness = await Harness.CreateAsync();

        // The accessor's context flows by async local, so it is set here, where the setup runs from; without it Orchard's
        // setup stops before it checks the database.
        harness.HttpContextAccessor.HttpContext = new DefaultHttpContext();

        await harness.Service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.Equal(TenantState.Initializing, harness.RegisteredStateDuringSetup);
    }

    /// <summary>
    /// Review 11 (leftover shell): a failed setup leaves the tenant behind, saved with the job that created it. Another
    /// buyer's job for the same name is refused instead of taking it over with the first buyer's tenant id, and the first
    /// buyer's own retry still takes it over.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_AnotherJobForTheSameName_DoesNotTakeOverTheLeftoverTenant()
    {
        var harness = await Harness.CreateAsync();
        var cancellationToken = TestContext.Current.CancellationToken;

        await harness.Service.ProvisionAsync("job-1", cancellationToken);
        var tenantId = harness.Settings.Saved["qasite1"].TenantId;

        var status = await harness.Service.ProvisionAsync("job-2", cancellationToken);

        Assert.Equal(TenantProvisioningStatus.Failed, status);
        Assert.Contains("already in use", (await harness.Jobs.FindByIdAsync("job-2", cancellationToken)).LastError);
        Assert.False(string.IsNullOrEmpty(tenantId));
        Assert.Equal(tenantId, harness.Settings.Saved["qasite1"].TenantId);
        Assert.Equal("job-1", harness.Settings.Saved["qasite1"][SubscriptionConstants.ProvisioningJobSetting]);

        await harness.Service.ProvisionAsync("job-1", cancellationToken);

        Assert.DoesNotContain("already in use", (await harness.Jobs.FindByIdAsync("job-1", cancellationToken)).LastError);
        Assert.Equal(tenantId, harness.Settings.Saved["qasite1"].TenantId);
    }

    private sealed class Harness
    {
        public TenantProvisioningService Service { get; private set; }

        public RunningShellTable Table { get; private init; }

        public InMemoryShellSettingsManager Settings { get; private init; }

        public InMemoryTenantProvisioningJobStore Jobs { get; private init; }

        /// <summary>
        /// The state of the tenant the shell host holds, read while Orchard's setup checks the database.
        /// </summary>
        public TenantState? RegisteredStateDuringSetup { get; private set; }

        /// <summary>
        /// The job the tenant the shell host holds names as the one that finished it, read at the same time.
        /// </summary>
        public string MarkDuringSetup { get; private set; }

        public ShellHost ShellHost { get; private init; }

        public HttpContextAccessor HttpContextAccessor { get; private set; }

        public static async Task<Harness> CreateAsync()
        {
            var settingsManager = new InMemoryShellSettingsManager();
            var table = new RunningShellTable();
            var shellHost = new ShellHost(
                settingsManager,
                Mock.Of<IShellContextFactory>(),
                table,
                Mock.Of<IExtensionManager>(),
                NullLogger<ShellHost>.Instance);

            // The store: the Default tenant, running, with no host and no prefix, as most installations have it.
            var store = new ShellSettings { Name = ShellSettings.DefaultShellName };
            store.AsRunning();
            await settingsManager.SaveSettingsAsync(store);
            await shellHost.ReloadShellContextAsync(store, eventSource: false);

            var jobs = new InMemoryTenantProvisioningJobStore(CreateJob("job-1", "buyer-a"), CreateJob("job-2", "buyer-b"));

            var harness = new Harness { Table = table, Settings = settingsManager, Jobs = jobs, ShellHost = shellHost };
            var siteService = SiteServiceFactory.Create(new SubscriptionOnboardingSettings { AllowPrefixOnStoreHost = true });
            var httpContextAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };

            var service = new TenantProvisioningService(
                jobs,
                siteService,
                shellHost,
                settingsManager,
                CreateFailingSetupService(shellHost, httpContextAccessor, () =>
                {
                    var registered = shellHost.TryGetSettings("qasite1", out var settings) ? settings : null;

                    harness.RegisteredStateDuringSetup = registered?.State;
                    harness.MarkDuringSetup = registered?[SubscriptionConstants.SetUpByJobSetting];
                }),
                _protection,
                new LocalLock(NullLogger<LocalLock>.Instance),
                SecretServices.Create(_protection),
                Mock.Of<ISession>(),
                new FixedClock(_now),
                NullLogger<TenantProvisioningService>.Instance,
                new TenantPurchaseRulesProvider(siteService, shellHost, httpContextAccessor, Options.Create(new AdminOptions()), new SoldTenantProfiles(), CreateSessionStore(), StoreRoutes.Create(), jobs),
                new TenantProvisioningFollowUp(
                    CreateSubscriptions(),
                    jobs,
                    shellHost,
                    settingsManager,
                    new FixedClock(_now),
                    [],
                    [],
                    TestPaymentRelease.Create(jobs, CreateSubscriptions(), shellHost, new FixedClock(_now)),
                    siteService,
                    NullLogger<TenantProvisioningFollowUp>.Instance));

            harness.Service = service;
            harness.HttpContextAccessor = httpContextAccessor;

            return harness;
        }

        // A site bought once, with no subscription.
        private static SubscriptionManager CreateSubscriptions()
            => new(new InMemorySubscriptionStore(), [], NullLogger<CatalogManager<Subscription>>.Instance);

        // Two buyers of the same name: the second checkout passed its checks before the first buyer's failed setup left a
        // tenant behind.
        private static TenantProvisioningJob CreateJob(string itemId, string ownerId)
            => new()
            {
                ItemId = itemId,
                OwnerId = ownerId,
                TenantName = "qasite1",
                TenantTitle = "QA Customer Site",
                Prefix = "qasite1",
                AdminUsername = "siteadmin",
                AdminEmail = "siteadmin@example.com",
                ProtectedAdminPassword = _protection
                    .CreateProtector(SubscriptionConstants.ProtectorPurposes.TenantOnboardingStep)
                    .Protect("Password!1"),
                RecipeName = "Blog",
                FeatureProfile = "sold-tenant",
                CheckoutSessionId = "session-1",
                Status = TenantProvisioningStatus.Pending,
                CreatedUtc = _now,
            };

        // Orchard Core's own setup service, failing the way any setup error does: it reports the error and reloads the
        // tenant from storage.
        private static SetupService CreateFailingSetupService(IShellHost shellHost, IHttpContextAccessor httpContextAccessor, Action whileValidating)
        {
            var environment = new Mock<IHostEnvironment>();
            environment.SetupGet(e => e.ApplicationName).Returns("CrestApps.OrchardCore.Cms.Web");

            var idGenerator = new Mock<ISetupUserIdGenerator>();
            idGenerator.Setup(g => g.GenerateUniqueId()).Returns("4ADMINUSERID");

            var harvester = new Mock<IRecipeHarvester>();
            harvester.Setup(h => h.HarvestRecipesAsync()).ReturnsAsync([new RecipeDescriptor { Name = "Blog", IsSetupRecipe = true }]);

            var validator = new Mock<IDbConnectionValidator>();
            validator.Setup(v => v.ValidateAsync(It.IsAny<DbConnectionValidatorContext>()))
                .Callback(whileValidating)
                .ReturnsAsync(DbConnectionValidatorResult.InvalidConnection);

            return new SetupService(
                shellHost,
                environment.Object,
                Mock.Of<IShellContextFactory>(),
                idGenerator.Object,
                [harvester.Object],
                NullLogger<SetupService>.Instance,
                new KeyStringLocalizer<SetupService>(),
                Mock.Of<IHostApplicationLifetime>(),
                httpContextAccessor,
                validator.Object);
        }

        private static global::CrestApps.OrchardCore.Checkout.ICheckoutSessionStore CreateSessionStore()
        {
            var session = new global::CrestApps.OrchardCore.Checkout.CheckoutSession { SessionId = "session-1" };
            var step = new global::CrestApps.OrchardCore.Checkout.CheckoutFlowStep { Key = SubscriptionConstants.StepKey.TenantProvisioning };
            step.Data["RecipeName"] = "Blog";
            step.Data["FeatureProfile"] = "sold-tenant";
            session.Steps.Add(step);

            var store = new Mock<global::CrestApps.OrchardCore.Checkout.ICheckoutSessionStore>();
            store.Setup(s => s.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(session);

            return store.Object;
        }
    }

    private sealed class SoldTenantProfiles : ITenantFeatureProfileCatalog
    {
        public Task<IReadOnlyCollection<string>> GetProfileIdsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyCollection<string>>(["sold-tenant"]);
    }

    private sealed class FixedClock : IClock
    {
        private readonly Clock _inner = new();

        public FixedClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTime UtcNow { get; }

        public ITimeZone GetTimeZone(string timeZoneId) => _inner.GetTimeZone(timeZoneId);

        public ITimeZone[] GetTimeZones() => _inner.GetTimeZones();

        public ITimeZone GetSystemTimeZone() => _inner.GetSystemTimeZone();

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
            => _inner.ConvertToTimeZone(dateTimeOffset, timeZone);
    }

    private sealed class KeyStringLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
