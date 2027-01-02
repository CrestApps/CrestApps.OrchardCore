using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Abstractions.Setup;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.Settings;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using OrchardCore.Recipes.Models;
using OrchardCore.Setup.Services;
using OrchardCore.Workflows.Services;
using Xunit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Creating the site a customer paid for is the one part of a subscription that cannot be undone by hand
/// cheaply. These tests pin the two things that stopped it working at all.
/// </summary>
/// <remarks>
/// Both were found by selling a site on a running installation. Nothing gave the new tenant a database, so
/// setup refused every time with "DatabaseProvider setting is required"; and because setup registers the
/// tenant before it creates anything, the failed attempt left the name behind in the shell host, so every
/// retry then failed with a name collision the previous attempt had invented — a job that failed once could
/// never succeed.
/// </remarks>
public sealed class TenantProvisioningServiceTests
{
    private static readonly DateTime _now = new(2024, 8, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly EphemeralDataProtectionProvider _protection = new();

    /// <summary>
    /// Setup refuses without a database provider, and nobody is around to choose one for a self-service
    /// purchase, so an installation that has configured nothing still creates the site.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WithNothingConfigured_CreatesTheSiteOnSqlite()
    {
        var (service, setup, _) = CreateService(new SubscriptionOnboardingSettings());

        await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        var settings = setup.Captured.ShellSettings;

        Assert.Equal("Sqlite", settings["DatabaseProvider"]);
        Assert.Equal("Sqlite", setup.Captured.Properties[SetupConstants.DatabaseProvider]);

        // A file-per-site provider needs no prefix, and giving it one only makes the table names odd.
        Assert.True(string.IsNullOrEmpty(settings["TablePrefix"]));
    }

    /// <summary>
    /// The operator's database is used when they have configured one, and sites that share it are kept
    /// apart by a prefix nobody has to invent.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WithAConfiguredDatabase_UsesItAndDerivesATablePrefix()
    {
        var (service, setup, _) = CreateService(new SubscriptionOnboardingSettings
        {
            DatabaseProvider = "Postgres",
            ProtectedConnectionString = _protection
                .CreateProtector(SubscriptionConstants.ProtectorPurposes.OnboardingConnectionString)
                .Protect("Host=db;Database=saas"),
            Schema = "public",
        });

        await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        var settings = setup.Captured.ShellSettings;

        Assert.Equal("Postgres", settings["DatabaseProvider"]);
        Assert.Equal("Host=db;Database=saas", settings["ConnectionString"]);
        Assert.Equal("public", settings["Schema"]);
        Assert.Equal("qasite1", settings["TablePrefix"]);
    }

    /// <summary>
    /// A name a real site already answers to cannot be taken, whatever the customer paid.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheNameBelongsToARunningSite_Fails()
    {
        var running = new ShellSettings { Name = "qasite1" };
        running.AsRunning();

        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), existing: running);

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.Equal(TenantProvisioningStatus.Failed, status);
        Assert.Contains("already in use", store.Jobs.First().LastError);
        Assert.Null(setup.Captured);
    }

    /// <summary>
    /// The residue of this job's own failed attempt is not a collision. Reading it as one is what made a
    /// job that failed once fail forever, on a site the customer had already paid for.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenAnUninitializedShellOfTheSameNameExists_StillCreatesTheSite()
    {
        var leftOver = new ShellSettings { Name = "qasite1" };
        leftOver.AsUninitialized();
        leftOver[SubscriptionConstants.ProvisioningJobSetting] = "job-1";

        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), existing: leftOver);

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.NotNull(setup.Captured);
        Assert.Equal("/qasite1", store.Jobs.First().SiteUrl);
    }

    /// <summary>
    /// Review 11 (leftover shell): an uninitialized tenant another job saved, or one saved before jobs were recorded on the
    /// tenant, belongs to somebody else. Taking it over would give this buyer that tenant's id.
    /// </summary>
    [Theory]
    [InlineData("job-of-another-buyer")]
    [InlineData(null)]
    public async Task ProvisionAsync_WhenAnUninitializedShellOfTheSameNameBelongsToAnotherJob_FailsAndKeepsItsTenantId(string savedBy)
    {
        var leftOver = new ShellSettings { Name = "qasite1" };
        leftOver.AsUninitialized();
        leftOver.VersionId = "TENANT-OF-BUYER-A";
        leftOver[SubscriptionConstants.ProvisioningJobSetting] = savedBy;

        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), existing: leftOver);

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.Equal(TenantProvisioningStatus.Failed, status);
        Assert.Null(setup.Captured);
        Assert.Contains("already in use", store.Jobs.First().LastError);
    }

    /// <summary>
    /// Round 2 (Mild): a job blocked by a leftover tenant counted each check as an attempt, was abandoned and dropped its
    /// password, so "remove it and retry" could no longer work.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_BlockedByALeftoverTenant_IsNeverAbandoned_AndKeepsItsPassword()
    {
        var leftOver = new ShellSettings { Name = "qasite1" };
        leftOver.AsUninitialized();
        leftOver[SubscriptionConstants.ProvisioningJobSetting] = null;

        var (service, _, store) = CreateService(new SubscriptionOnboardingSettings(), existing: leftOver);

        for (var i = 0; i < 10; i++)
        {
            store.Jobs.First().NextAttemptUtc = null;
            await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);
        }

        var job = store.Jobs.First();

        Assert.Equal(TenantProvisioningStatus.Failed, job.Status);
        Assert.NotNull(job.ProtectedAdminPassword);
        Assert.True(job.AttemptCount < 5);
        Assert.NotNull(job.NextAttemptUtc);
    }

    /// <summary>
    /// Review 11 C4: a site bought with a promise to pay is built once the payment arrives, never because a job was run.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_AJobWaitingForPayment_IsNotBuilt()
    {
        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), status: TenantProvisioningStatus.AwaitingPayment);

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.Equal(TenantProvisioningStatus.AwaitingPayment, status);
        Assert.Null(setup.Captured);
        Assert.Equal(TenantProvisioningStatus.AwaitingPayment, store.Jobs.First().Status);
        Assert.Equal(0, store.Jobs.First().AttemptCount);
    }

    /// <summary>
    /// Review 11 C6: the profile the tenant gets is the plan's, as the recipe is; a job naming another profile that exists
    /// is refused.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WithAFeatureProfileOtherThanThePlans_FailsAndCreatesNothing()
    {
        var (service, setup, _) = CreateService(new SubscriptionOnboardingSettings(), knownProfiles: ["sold-tenant", "unrestricted"], featureProfile: "unrestricted", planFeatureProfile: "sold-tenant");

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.NotEqual(TenantProvisioningStatus.Succeeded, status);
        Assert.Null(setup.Captured);
    }

    /// <summary>
    /// Review 11 C6: a checkout whose plan profile can't be read is refused, as one whose plan recipe can't be read is.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenThePlansFeatureProfileCannotBeRead_FailsAndCreatesNothing()
    {
        var (service, setup, _) = CreateService(new SubscriptionOnboardingSettings(), planFeatureProfile: null);

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.NotEqual(TenantProvisioningStatus.Succeeded, status);
        Assert.Null(setup.Captured);
    }

    /// <summary>
    /// Review 11 C6: a profile named with other case or spaces (a plan from a recipe or an import) is written to the tenant
    /// as the catalog's own key, so Orchard finds it however its document compares keys.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WritesTheCatalogsExactFeatureProfileKey()
    {
        var (service, setup, _) = CreateService(new SubscriptionOnboardingSettings(), featureProfile: " SOLD-Tenant ", planFeatureProfile: "Sold-Tenant");

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal("sold-tenant", setup.Captured.ShellSettings["FeatureProfile"]);
    }

    /// <summary>
    /// A setup that reports its failure as a message rather than an exception still has to leave something
    /// behind on the job for an operator to act on.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenSetupReportsAnError_RecordsItOnTheJob()
    {
        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings());
        setup.Error = "The provided connection string is invalid.";

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.Equal(TenantProvisioningStatus.Failed, status);
        Assert.Contains("connection string", store.Jobs.First().LastError);
    }

    /// <summary>
    /// SEC-C18: a sold site with no feature profile would let its buyer enable any feature the host has, including the
    /// ones that reach the host itself, so provisioning refuses it.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WithoutAFeatureProfile_FailsAndCreatesNothing()
    {
        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), featureProfile: null);

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.NotEqual(TenantProvisioningStatus.Succeeded, status);
        Assert.Null(setup.Captured);
        Assert.Contains("feature profile", store.Jobs.First().LastError, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A site paid for before plans had to name a feature profile has none on its checkout or its job. The error told staff
    /// to choose one on the plan and retry, but only the checkout was read, so the retry failed the same way until the job
    /// was abandoned with its password gone.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_BoughtBeforeItsPlanNamedAFeatureProfile_IsCreatedOnceThePlanNamesOne()
    {
        // Arrange
        var plan = new ContentItem { ContentItemId = "plan-1" };
        plan.Weld(new TenantOnboardingPart());

        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), featureProfile: null, planFeatureProfile: null, plan: plan);

        for (var i = 0; i < 10; i++)
        {
            await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);
        }

        var waiting = store.Jobs.First();
        var waitingStatus = waiting.Status;
        var keptPassword = waiting.ProtectedAdminPassword;

        // A profile that doesn't exist is asked for again, not kept on the job.
        plan.Alter<TenantOnboardingPart>(part => part.FeatureProfile = "misspelled");
        await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        // Act
        plan.Alter<TenantOnboardingPart>(part => part.FeatureProfile = "sold-tenant");
        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Failed, waitingStatus);
        Assert.NotNull(keptPassword);
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.Equal("sold-tenant", setup.Captured.ShellSettings["FeatureProfile"]);
        Assert.Equal("sold-tenant", store.Jobs.First().FeatureProfile);
    }

    /// <summary>
    /// SEC-C18: Orchard treats a profile it can't find as "everything allowed", so a job naming a profile that was renamed
    /// or deleted since the purchase is refused, not created unrestricted.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WithAFeatureProfileThatNoLongerExists_FailsAndCreatesNothing()
    {
        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), knownProfiles: ["another-profile"]);

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.NotEqual(TenantProvisioningStatus.Succeeded, status);
        Assert.Null(setup.Captured);
        Assert.Contains("FeatureProfileNotFound", store.Jobs.First().LastError, StringComparison.Ordinal);
    }

    /// <summary>
    /// SEC-C2: a job recorded before the fix with a recipe the buyer chose, which exists on the host, is checked against
    /// the recipe the plan named, not against itself.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WithARecipeThePlanDidNotName_FailsAndCreatesNothing()
    {
        var (service, setup, _) = CreateService(new SubscriptionOnboardingSettings(), recipeName: "Agency", planRecipe: "Blog");

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.NotEqual(TenantProvisioningStatus.Succeeded, status);
        Assert.Null(setup.Captured);
    }

    /// <summary>
    /// SEC-C2: a recipe that is not available is a failure, never a quiet fall back to whatever recipe comes first.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WithARecipeThatIsNotAvailable_FailsInsteadOfUsingAnother()
    {
        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), recipeName: "SaaS");

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.NotEqual(TenantProvisioningStatus.Succeeded, status);
        Assert.Null(setup.Captured);
    }

    /// <summary>
    /// SEC-C2: a job saved before the rules existed is checked again before the site is set up.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WithAReservedPrefix_FailsAndCreatesNothing()
    {
        var (service, setup, _) = CreateService(new SubscriptionOnboardingSettings { AllowCustomPrefix = true }, prefix: "admin");

        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.NotEqual(TenantProvisioningStatus.Succeeded, status);
        Assert.Null(setup.Captured);
    }

    /// <summary>
    /// A site paid for before a rule existed is checked against the rule before anything is tried. It was abandoned after
    /// five checks and the buyer's password erased, so correcting the settings and retrying could no longer create it. It
    /// waits for a person instead, as one blocked by a leftover tenant does.
    /// </summary>
    [Theory]
    [InlineData("reserved-prefix")]
    [InlineData("recipe-not-available")]
    [InlineData("recipe-not-the-plans")]
    [InlineData("profile-not-the-plans")]
    [InlineData("profile-gone")]
    public async Task ProvisionAsync_RefusedByARule_IsNeverAbandoned_AndKeepsItsPassword(string refusedFor)
    {
        // Arrange
        var onboarding = new SubscriptionOnboardingSettings { AllowCustomPrefix = true };
        var (service, setup, store) = refusedFor switch
        {
            "reserved-prefix" => CreateService(onboarding, prefix: "admin"),
            "recipe-not-available" => CreateService(onboarding, recipeName: "SaaS"),
            "recipe-not-the-plans" => CreateService(onboarding, recipeName: "Agency", planRecipe: "Blog"),
            "profile-not-the-plans" => CreateService(onboarding, knownProfiles: ["sold-tenant", "unrestricted"], featureProfile: "unrestricted"),
            _ => CreateService(onboarding, knownProfiles: ["another-profile"]),
        };

        // Act
        for (var i = 0; i < 10; i++)
        {
            store.Jobs.First().NextAttemptUtc = null;
            await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);
        }

        // Assert
        var job = store.Jobs.First();

        Assert.Null(setup.Captured);
        Assert.Equal(TenantProvisioningStatus.Failed, job.Status);
        Assert.NotNull(job.ProtectedAdminPassword);
        Assert.Equal(_now.AddHours(1), job.NextAttemptUtc);
    }

    /// <summary>
    /// A setup that ran and keeps failing is still given up after five attempts, and its password dropped.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenSetupKeepsFailing_IsAbandoned_AndDropsItsPassword()
    {
        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings());
        setup.Error = "The provided connection string is invalid.";

        for (var i = 0; i < 5; i++)
        {
            store.Jobs.First().NextAttemptUtc = null;
            await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);
        }

        Assert.Equal(TenantProvisioningStatus.Abandoned, store.Jobs.First().Status);
        Assert.Null(store.Jobs.First().ProtectedAdminPassword);
    }

    /// <summary>
    /// SEC-C16: the subscription gains the tenant entitlement only once the site exists, and it names the job that
    /// created it.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSiteIsCreated_GrantsAnEntitlementNamingTheJob()
    {
        var subscription = new Subscription { ItemId = "sub-1" };
        var (service, _, _) = CreateService(new SubscriptionOnboardingSettings(), subscription: subscription);

        await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        var entitlement = Assert.Single(subscription.Entitlements);
        Assert.Equal(SubscriptionConstants.EntitlementKinds.Tenant, entitlement.Kind);
        Assert.Equal("qasite1", entitlement.Value);
        Assert.Equal("job-1", entitlement.Data[SubscriptionConstants.EntitlementData.ProvisioningJobId]);
    }

    /// <summary>
    /// SEC-C16: a failed job grants nothing, so revoking the subscription can never touch the tenant that already had
    /// the name.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheNameIsTaken_GrantsNoEntitlement()
    {
        var running = new ShellSettings { Name = "qasite1" };
        running.AsRunning();
        var subscription = new Subscription { ItemId = "sub-1" };

        var (service, _, _) = CreateService(new SubscriptionOnboardingSettings(), existing: running, subscription: subscription);

        await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        Assert.Empty(subscription.Entitlements);
    }

    /// <summary>
    /// Round 3 (Medium): a site was built even when the subscription it was bought with had already ended, and nothing
    /// suspended it afterwards. The job is given up and nothing is created.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSubscriptionHasEnded_GivesUpAndCreatesNothing()
    {
        // Arrange
        var subscription = new Subscription { ItemId = "sub-1", Status = SubscriptionStatus.Expired, CurrentPeriodEndUtc = _now.AddDays(-1) };
        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), subscription: subscription);

        // Act
        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Abandoned, status);
        Assert.Null(setup.Captured);
        Assert.Null(store.Jobs.First().ProtectedAdminPassword);
        Assert.Empty(subscription.Entitlements);
    }

    /// <summary>
    /// Round 3 (Medium): a subscription that stopped being current while its site was being built had found no site to
    /// suspend, so the site is suspended as soon as it exists.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_WhenTheSubscriptionIsNotCurrent_SuspendsTheNewSite()
    {
        // Arrange
        var subscription = new Subscription { ItemId = "sub-1", Status = SubscriptionStatus.Paused, CurrentPeriodEndUtc = _now.AddDays(20) };
        var handler = new RecordingLifecycleHandler();
        var services = new ServiceCollection()
            .AddSingleton<ISubscriptionLifecycleHandler>(handler)
            .BuildServiceProvider();
        var (service, setup, store) = CreateService(new SubscriptionOnboardingSettings(), subscription: subscription, services: services);

        // Act
        var status = await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, status);
        Assert.NotNull(setup.Captured);
        var context = Assert.Single(handler.Contexts);
        Assert.Same(subscription, context.Subscription);
        Assert.Single(context.Subscription.Entitlements);
        Assert.Equal(TenantProvisioningStatus.Succeeded, store.Jobs.First().Status);
    }

    [Fact]
    public async Task ProvisionAsync_WhenTheSubscriptionIsCurrent_SuspendsNothing()
    {
        // Arrange
        var handler = new RecordingLifecycleHandler();
        var services = new ServiceCollection()
            .AddSingleton<ISubscriptionLifecycleHandler>(handler)
            .BuildServiceProvider();
        var (service, _, _) = CreateService(new SubscriptionOnboardingSettings(), subscription: new Subscription { ItemId = "sub-1" }, services: services);

        // Act
        await service.ProvisionAsync("job-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(handler.Contexts);
    }

    private sealed class RecordingLifecycleHandler : SubscriptionLifecycleHandlerBase
    {
        public List<SubscriptionLifecycleContext> Contexts { get; } = [];

        public override Task ChangedAsync(SubscriptionLifecycleContext context)
        {
            Contexts.Add(context);

            return Task.CompletedTask;
        }
    }

    private static (TenantProvisioningService Service, RecordingSetupService Setup, InMemoryTenantProvisioningJobStore Store) CreateService(
        SubscriptionOnboardingSettings onboarding,
        ShellSettings existing = null,
        string featureProfile = "sold-tenant",
        string recipeName = "Blog",
        string prefix = "qasite1",
        Subscription subscription = null,
        string[] knownProfiles = null,
        string planRecipe = null,
        TenantProvisioningStatus status = TenantProvisioningStatus.Pending,
        string planFeatureProfile = "sold-tenant",
        IServiceProvider services = null,
        ContentItem plan = null)
    {
        knownProfiles ??= ["sold-tenant"];
        planRecipe ??= recipeName;

        var store = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            TenantName = "qasite1",
            TenantTitle = "QA Customer Site",
            Prefix = prefix,
            AdminUsername = "siteadmin",
            AdminEmail = "siteadmin@example.com",
            ProtectedAdminPassword = _protection
                .CreateProtector(SubscriptionConstants.ProtectorPurposes.TenantOnboardingStep)
                .Protect("Password!1"),
            RecipeName = recipeName,
            FeatureProfile = featureProfile,
            SubscriptionId = subscription?.ItemId,
            CheckoutSessionId = "session-1",
            Status = status,
            CreatedUtc = _now,
        });

        var shellHost = new Mock<IShellHost>();
        var found = existing;
        shellHost.Setup(h => h.TryGetSettings(It.IsAny<string>(), out found)).Returns(existing is not null);

        var settingsManager = new Mock<IShellSettingsManager>();
        settingsManager.Setup(m => m.CreateDefaultSettings()).Returns(() => new ShellSettings());

        var setup = new RecordingSetupService();
        var contents = new Mock<IContentManager>();
        contents.Setup(manager => manager.GetAsync("plan-1", It.IsAny<VersionOptions>())).ReturnsAsync(plan);

        // These sites answer on a prefix of the store's address, which the operator chooses explicitly.
        onboarding.AllowPrefixOnStoreHost = true;

        var siteService = SiteServiceFactory.Create(onboarding);

        var service = new TenantProvisioningService(
            store,
            siteService,
            shellHost.Object,
            settingsManager.Object,
            setup,
            _protection,
            new LocalLock(NullLogger<LocalLock>.Instance),
            SecretServices.Create(_protection),
            CreateSession(),
            new ProvisioningClock(_now),
            NullLogger<TenantProvisioningService>.Instance,
            new TenantPurchaseRulesProvider(siteService, shellHost.Object, new HttpContextAccessor(), Options.Create(new AdminOptions()), new FixedFeatureProfileCatalog(knownProfiles), CreateSessionStore(planRecipe, planFeatureProfile), StoreRoutes.Create(), new CrestApps.OrchardCore.Tests.Subscriptions.Fakes.InMemoryTenantProvisioningJobStore(), contentManager: contents.Object),
            new TenantProvisioningFollowUp(
                CreateSubscriptionManager(subscription),
                store,
                shellHost.Object,
                settingsManager.Object,
                new ProvisioningClock(_now),
                services?.GetServices<ISubscriptionLifecycleHandler>() ?? [],
                services?.GetServices<IWorkflowManager>() ?? [],
                TestPaymentRelease.Create(store, CreateSubscriptionManager(subscription), shellHost.Object, new ProvisioningClock(_now)),
                siteService,
                NullLogger<TenantProvisioningFollowUp>.Instance));

        return (service, setup, store);
    }

    // The shared test clock refuses every time-zone member, and setup asks for the system zone.
    private sealed class ProvisioningClock : IClock
    {
        private readonly Clock _inner = new();

        public ProvisioningClock(DateTime utcNow)
        {
            UtcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        }

        public DateTime UtcNow { get; }

        public ITimeZone GetTimeZone(string timeZoneId) => _inner.GetTimeZone(timeZoneId);

        public ITimeZone[] GetTimeZones() => _inner.GetTimeZones();

        public ITimeZone GetSystemTimeZone() => _inner.GetSystemTimeZone();

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
            => _inner.ConvertToTimeZone(dateTimeOffset, timeZone);
    }

    private static ISubscriptionManager CreateSubscriptionManager(Subscription subscription)
    {
        var manager = new Mock<ISubscriptionManager>();
        manager.Setup(m => m.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(subscription);
        manager.Setup(m => m.GetByCheckoutSessionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(subscription is null ? [] : [subscription]);

        return manager.Object;
    }

    private static ISession CreateSession()
    {
        var session = new Mock<ISession>();
        session.Setup(s => s.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        return session.Object;
    }

    private static global::CrestApps.OrchardCore.Checkout.ICheckoutSessionStore CreateSessionStore(string planRecipe, string planFeatureProfile)
    {
        var session = new global::CrestApps.OrchardCore.Checkout.CheckoutSession { SessionId = "session-1", ReferenceId = "plan-1" };
        var step = new global::CrestApps.OrchardCore.Checkout.CheckoutFlowStep { Key = SubscriptionConstants.StepKey.TenantProvisioning };
        step.Data["RecipeName"] = planRecipe;
        step.Data["FeatureProfile"] = planFeatureProfile;
        session.Steps.Add(step);

        var store = new Mock<global::CrestApps.OrchardCore.Checkout.ICheckoutSessionStore>();
        store.Setup(s => s.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(session);

        return store.Object;
    }

    private sealed class FixedFeatureProfileCatalog : ITenantFeatureProfileCatalog
    {
        private readonly IReadOnlyCollection<string> _profiles;

        public FixedFeatureProfileCatalog(IReadOnlyCollection<string> profiles)
        {
            _profiles = profiles;
        }

        public Task<IReadOnlyCollection<string>> GetProfileIdsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(_profiles);
    }

    private sealed class RecordingSetupService : ISetupService
    {
        public SetupContext Captured { get; private set; }

        public string Error { get; set; }

        public Task<IEnumerable<RecipeDescriptor>> GetSetupRecipesAsync()
            => Task.FromResult<IEnumerable<RecipeDescriptor>>([new RecipeDescriptor { Name = "Blog" }, new RecipeDescriptor { Name = "Agency" }]);

        public Task<string> SetupAsync(SetupContext context)
        {
            Captured = context;

            if (Error is not null)
            {
                context.Errors["setup"] = Error;
            }

            return Task.FromResult(string.Empty);
        }
    }
}
