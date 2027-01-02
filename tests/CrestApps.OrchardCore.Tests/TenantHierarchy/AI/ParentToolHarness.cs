using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Core.Indexes;
using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Migrations;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Settings;
using OrchardCore.Setup.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using IYesSqlSession = YesSql.ISession;
using IYesSqlStore = YesSql.IStore;
using YesSqlStoreFactory = YesSql.StoreFactory;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy.AI;

/// <summary>
/// Runs the parent-side tools on the real <see cref="ChildTenantManager"/> and <see cref="AccessGrantManager"/>, with the
/// registry, the grants and the sessions in a SQLite database the module's migration creates. The broker, which touches
/// other tenants, is a double that keeps a runtime state per entry and records what it was asked to do.
/// </summary>
internal sealed class ParentToolHarness : IAsyncDisposable
{
    private readonly string _databasePath;
    private readonly IYesSqlStore _store;

    private ParentToolHarness(string databasePath, IYesSqlStore store, IYesSqlSession session, ShellSettings settings)
    {
        _databasePath = databasePath;
        _store = store;
        Session = session;
        Settings = settings;
        EntryStore = new ChildTenantEntryStore(session);
    }

    public IYesSqlSession Session { get; }

    public ShellSettings Settings { get; }

    public ChildTenantEntryStore EntryStore { get; }

    public Dictionary<string, ChildTenantRuntimeState> States { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the version of the settings of each child tenant. Every change of its state gives it another one.
    /// </summary>
    public Dictionary<string, string> Versions { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the entries whose tenant exists, but belongs to another parent now.
    /// </summary>
    public HashSet<string> MovedTenants { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the entries whose next removal throws.
    /// </summary>
    public HashSet<string> ThrowingRemovals { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the entries whose next suspension throws.
    /// </summary>
    public HashSet<string> ThrowingSuspensions { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the hosts another tenant took.
    /// </summary>
    public HashSet<string> TakenHosts { get; } = new(StringComparer.Ordinal);

    public List<string> BrokerCalls { get; } = [];

    public List<ChildFeatureInfo> Features { get; } = [];

    /// <summary>
    /// Gets the feature profiles the parent may use.
    /// </summary>
    public List<TenantFeatureProfile> FeatureProfiles { get; } = [];

    /// <summary>
    /// Gets the kinds of record child tenants can belong to.
    /// </summary>
    public List<IRecordSource> RecordSources { get; } = [];

    /// <summary>
    /// Gets the events written to the audit trail, oldest first.
    /// </summary>
    public List<AuditTrailContext<HierarchyAuditEvent>> AuditEvents { get; } = [];

    /// <summary>
    /// Gets the keys of the locks another run holds, so taking one of them fails.
    /// </summary>
    public HashSet<string> HeldLocks { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets how long each lock was waited for, by its key.
    /// </summary>
    public Dictionary<string, TimeSpan> LockWaits { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the entries whose tenant was written, although the entry does not name it.
    /// </summary>
    public HashSet<string> WrittenTenants { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the sender of e-mails, which can't send any until a test sets it up.
    /// </summary>
    public Mock<ITemplatedEmailSender> Emails { get; } = new();

    /// <summary>
    /// Gets or sets what the broker answers when it is asked to invite an administrator.
    /// </summary>
    public Func<string, string, ChildAdministratorInvitation> Invite { get; set; }

    /// <summary>
    /// Gets or sets why the next settings of a new child tenant are not written, or <see langword="null"/>.
    /// </summary>
    public string CreateError { get; set; }

    /// <summary>
    /// Gets or sets why the next setups fail, or <see langword="null"/> when they succeed.
    /// </summary>
    public string SetupError { get; set; }

    /// <summary>
    /// Gets or sets why the next removals fail, or <see langword="null"/> when they succeed.
    /// </summary>
    public string RemovalError { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the tenant of the next setups is still starting when the setup stops waiting.
    /// </summary>
    public bool IsSetupSlow { get; set; }

    public static async Task<ParentToolHarness> CreateAsync(Action<ParentTenantPolicy> configurePolicy = null)
    {
        var settings = TestShellSettings.Parent("firm");
        var policy = new ParentTenantPolicy
        {
            MaxChildren = 5,
            Recipes = ["Retail"],
        };

        configurePolicy?.Invoke(policy);
        TenantHierarchySettingsWriter.WritePolicy(settings, policy);

        var databasePath = Path.Combine(Path.GetTempPath(), $"tenant-hierarchy-tools-{Guid.NewGuid():N}.db");
        var store = YesSqlStoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={databasePath};Pooling=False"));

        store.RegisterIndexes(
        [
            new ChildTenantEntryIndexProvider(),
            new AccessGrantIndexProvider(),
            new DelegatedAccessCodeIndexProvider(),
            new DelegatedAccessSessionIndexProvider(),
            new TenantSwitcherPreferenceIndexProvider(),
        ]);

        await store.InitializeAsync(TestContext.Current.CancellationToken);
        await store.InitializeCollectionAsync(TenantHierarchyConstants.CollectionName, TestContext.Current.CancellationToken);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc));

        await using (var setupSession = store.CreateSession())
        {
            var transaction = await setupSession.BeginTransactionAsync(TestContext.Current.CancellationToken);

            // Only the grant store and the clock are used to seed the default grant.
            var grantManager = new AccessGrantManager(new AccessGrantStore(setupSession), new ChildTenantEntryStore(setupSession), null, null, null, null, clock.Object, null);
            var migration = new ParentTenantMigrations(grantManager, Mock.Of<ITenantHierarchyBroker>())
            {
                SchemaBuilder = new SchemaBuilder(store.Configuration, transaction),
            };

            await migration.CreateAsync();
            await migration.UpdateFrom1Async();
            await migration.UpdateFrom2Async();
            await setupSession.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return new ParentToolHarness(databasePath, store, store.CreateSession(), settings);
    }

    /// <summary>
    /// Gets the observers of child tenants to register.
    /// </summary>
    public List<IChildTenantObserver> Observers { get; } = [];

    public async Task<ChildTenantEntry> AddChildAsync(string slug, ChildTenantStatus status = ChildTenantStatus.Ready, ChildTenantRuntimeState state = ChildTenantRuntimeState.Running)
    {
        var entry = new ChildTenantEntry
        {
            EntryId = $"entry-{slug}",
            TenantId = $"tenant-{slug}",
            TenantName = $"t{slug.Replace("-", string.Empty, StringComparison.Ordinal)}",
            Slug = slug,
            DisplayName = char.ToUpperInvariant(slug[0]) + slug[1..],
            Host = $"{slug}.firm.platform.com",
            RecipeName = "Retail",
            Status = status,
            CreatedUtc = new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc),
        };

        await EntryStore.SaveAsync(entry);
        await EntryStore.SaveChangesAsync();
        SetState(entry.EntryId, state);

        return entry;
    }

    public ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null, ShellSettings settings = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        services.AddLogging();
        services.AddLocalization();
        services.AddOptions();
        services.AddSingleton(settings ?? Settings);
        services.AddSingleton(Session);
        services.AddSingleton<ChildTenantEntryStore>();
        services.AddSingleton<AccessGrantStore>();
        services.AddSingleton<DelegatedAccessSessionStore>();
        services.AddSingleton<DelegatedAccessCodeStore>();
        services.AddSingleton<DelegatedAccessIssuer>();
        services.AddSingleton<HierarchyAuditLog>();
        services.AddSingleton<HierarchyLabelsProvider>();
        services.AddSingleton<IRecordDirectory>(new RecordDirectory(RecordSources));
        services.AddSingleton<ChildTenantOwnerService>();
        services.AddSingleton<ChildTenantManager>();
        services.AddSingleton<ChildTenantAdministratorService>();
        services.AddSingleton(Emails.Object);
        services.AddSingleton(Mock.Of<ISiteService>(site => site.GetSiteSettingsAsync() == Task.FromResult(Mock.Of<ISite>(settings => settings.SiteName == "Firm"))));
        services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc), TimeSpan.Zero));
        services.AddSingleton<ChildTenantActivityRecorder>();
        services.AddSingleton(Mock.Of<IWebHostEnvironment>(environment => environment.EnvironmentName == "Production"));

        foreach (var observer in Observers)
        {
            services.AddSingleton(observer);
        }

        services.AddSingleton<IChildTenantProvisioner, ChildTenantAutomationService>();
        services.AddSingleton(CreateAuditTrailManager());
        services.AddSingleton<AccessGrantManager>();
        services.AddSingleton<ChildDatabaseProvisioning>();
        services.AddSingleton<IChildTenantDatabaseProvisioner, FakeProvisioner>();
        services.AddSingleton(new TenantHierarchyHostMarker());
        services.AddSingleton(CreateBroker());
        services.AddSingleton(CreateLock());
        services.AddSingleton(CreateSetupService());
        services.AddSingleton(CreateUserManager());
        services.AddSingleton(CreateRoleService());

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc));
        services.AddSingleton(clock.Object);

        // A deferred task asks the shell host for a new scope; without one it falls back to a scope of the same shell.
        var shellHost = new Mock<IShellHost>();
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ThrowsAsync(new InvalidOperationException("No shell host in tests."));
        services.AddSingleton(shellHost.Object);

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Runs work inside a shell scope of the parent, as a chat hub call does, so work deferred on it runs when it ends.
    /// </summary>
    public static async Task<T> InShellScopeAsync<T>(ServiceProvider provider, Func<IServiceProvider, Task<T>> work)
    {
        var context = new ShellContext
        {
            Settings = provider.GetRequiredService<ShellSettings>(),
            ServiceProvider = provider,
        };

        var result = default(T);

        await new ShellScope(context).UsingAsync(async scope => result = await work(scope.ServiceProvider), activateShell: false);

        return result;
    }

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);
    }

    private ChildTenantInfo ToInfo(ChildTenantEntry entry)
        => entry is null
            ? null
            : new ChildTenantInfo
            {
                Entry = entry,
                State = string.IsNullOrEmpty(entry.TenantId)
                    ? ChildTenantRuntimeState.ChangedByPlatform
                    : States.TryGetValue(entry.EntryId, out var state)
                    ? state
                    : entry.Status == ChildTenantStatus.Ready ? ChildTenantRuntimeState.Running : ChildTenantRuntimeState.Uninitialized,
                Address = $"https://{entry.Host}",
                SettingsVersionId = Versions.GetValueOrDefault(entry.EntryId),
            };

    /// <summary>
    /// Changes an entry in a session of its own, as another request does, so this one has an older copy.
    /// </summary>
    public async Task ChangeInAnotherRequestAsync(string entryId, Action<ChildTenantEntry> change)
    {
        await EntryStore.SaveChangesAsync();

        await using var session = _store.CreateSession();
        var store = new ChildTenantEntryStore(session);
        var entry = await store.FindByEntryIdAsync(entryId);
        change(entry);
        await store.SaveAsync(entry);
        await store.SaveChangesAsync();
    }

    /// <summary>
    /// Changes the state of a child tenant the way anybody does, such as a platform administrator.
    /// </summary>
    public void SetState(string entryId, ChildTenantRuntimeState state)
    {
        States[entryId] = state;
        Versions[entryId] = Guid.NewGuid().ToString("N");
    }

    private ITenantHierarchyBroker CreateBroker()
    {
        var broker = new Mock<ITenantHierarchyBroker>();

        broker.Setup(value => value.InviteChildAdministratorAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string entryId, string email, CancellationToken _) => Invite(entryId, email));

        broker.Setup(value => value.ListChildrenAsync())
            .Returns(async () => (IReadOnlyList<ChildTenantInfo>)(await EntryStore.ListAsync()).Select(ToInfo).ToList());
        broker.Setup(value => value.GetChildAsync(It.IsAny<string>()))
            .Returns((string id) => GetChildAsync(id));
        broker.Setup(value => value.RefreshChildAsync(It.IsAny<string>()))
            .Returns((string id) => GetChildAsync(id));
        broker.Setup(value => value.LinkChildAsync(It.IsAny<string>()))
            .Returns((string id) => LinkChildAsync(id));
        broker.Setup(value => value.IsHostInUseAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((string host, string _) => host.StartsWith("taken.", StringComparison.Ordinal) || TakenHosts.Contains(host));
        broker.Setup(value => value.CreateChildSettingsAsync(It.IsAny<string>(), It.IsAny<ChildDatabaseProvisioningResult>()))
            .Returns(async (string id, ChildDatabaseProvisioningResult _) =>
            {
                BrokerCalls.Add($"create:{id}");

                if (CreateError is not null)
                {
                    return TenantHierarchyResult.Failure(CreateError);
                }

                var entry = await EntryStore.FindByEntryIdAsync(id);
                entry.TenantId = $"tenant-{id}";
                await EntryStore.SaveAsync(entry);
                SetState(id, ChildTenantRuntimeState.Uninitialized);

                return TenantHierarchyResult.Success;
            });
        broker.Setup(value => value.SetupChildAsync(It.IsAny<string>()))
            .Returns(async (string id) =>
            {
                BrokerCalls.Add($"setup:{id}");
                var entry = await EntryStore.FindByEntryIdAsync(id);

                if (SetupError is not null)
                {
                    // A site that runs is not given up: its entry stays as it is.
                    if (States.GetValueOrDefault(id) != ChildTenantRuntimeState.Running)
                    {
                        entry.Status = ChildTenantStatus.Failed;
                        entry.Error = SetupError;
                        await EntryStore.SaveAsync(entry);
                    }

                    return TenantHierarchyResult.Failure(SetupError);
                }

                if (IsSetupSlow)
                {
                    SetState(id, ChildTenantRuntimeState.Running);

                    return TenantHierarchyResult.Busy("Still starting.");
                }

                entry.IsSetupAccountOpen = false;

                if (entry.Status is ChildTenantStatus.Provisioning or ChildTenantStatus.Failed)
                {
                    entry.Status = ChildTenantStatus.Ready;
                }

                await EntryStore.SaveAsync(entry);

                // A site that is suspended stays suspended.
                if (States.GetValueOrDefault(id) != ChildTenantRuntimeState.Suspended)
                {
                    SetState(id, ChildTenantRuntimeState.Running);
                }

                return TenantHierarchyResult.Success;
            });
        broker.Setup(value => value.UpdateChildSettingsAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) => Record($"update:{id}"));
        broker.Setup(value => value.SuspendChildAsync(It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync((string id, bool _) => ThrowingSuspensions.Contains(id)
                ? throw new InvalidOperationException("The settings could not be saved.")
                : ChangeState(id, "suspend", ChildTenantRuntimeState.Running, ChildTenantRuntimeState.Suspended));
        broker.Setup(value => value.ResumeChildAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) => ChangeState(id, "resume", ChildTenantRuntimeState.Suspended, ChildTenantRuntimeState.Running));
        broker.Setup(value => value.ReloadChildAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) => Record($"reload:{id}"));
        broker.Setup(value => value.RemoveChildAsync(It.IsAny<string>()))
            .ReturnsAsync((string id) => ThrowingRemovals.Contains(id)
                ? throw new InvalidOperationException("The database is not reachable. Password=hunter2")
                : RemovalError is not null
                ? TenantHierarchyResult.Failure(RemovalError)
                : Record($"remove:{id}"));
        broker.Setup(value => value.GetChildFeaturesAsync(It.IsAny<string>()))
            .ReturnsAsync(() => Features);
        broker.Setup(value => value.SetChildFeaturesAsync(It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
            .ReturnsAsync((string id, IEnumerable<string> ids, bool enable) => Record($"{(enable ? "enable" : "disable")}:{id}:{string.Join(",", ids)}"));
        broker.Setup(value => value.GetChildRolesAsync(It.IsAny<string>()))
            .ReturnsAsync(["Administrator", "Author", "Editor"]);

        broker.Setup(value => value.GetFeatureProfilesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => FeatureProfiles);
        broker.Setup(value => value.CheckPlanAsync(It.IsAny<ChildTenantPlan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChildTenantPlan plan, CancellationToken _) => CheckPlan(plan));
        broker.Setup(value => value.SetChildPlanAsync(It.IsAny<string>(), It.IsAny<ChildTenantPlan>(), It.IsAny<CancellationToken>()))
            .Returns(async (string id, ChildTenantPlan plan, CancellationToken _) =>
            {
                if (CheckPlan(plan) is { Succeeded: false } refusal)
                {
                    return refusal;
                }

                var entry = await EntryStore.FindByEntryIdAsync(id);
                entry.Plan = plan;
                await EntryStore.SaveAsync(entry);

                return Record($"plan:{id}");
            });

        return broker.Object;
    }

    private TenantHierarchyResult CheckPlan(ChildTenantPlan plan)
        => string.IsNullOrEmpty(plan?.FeatureProfile) || FeatureProfileNames.Resolve(plan.FeatureProfile, FeatureProfiles) is not null
            ? TenantHierarchyResult.Success
            : TenantHierarchyResult.Failure($"The feature profile '{plan.FeatureProfile}' is not allowed.");

    private async Task<ChildTenantInfo> GetChildAsync(string id)
        => ToInfo(await EntryStore.FindByEntryIdAsync(id));

    private async Task<ChildTenantLinkResult> LinkChildAsync(string id)
    {
        var entry = await EntryStore.FindByEntryIdAsync(id);

        if (MovedTenants.Contains(id))
        {
            return ChildTenantLinkResult.Refused;
        }

        if (!string.IsNullOrEmpty(entry.TenantId))
        {
            return States.GetValueOrDefault(id) == ChildTenantRuntimeState.ChangedByPlatform
                ? ChildTenantLinkResult.Missing
                : ChildTenantLinkResult.Linked;
        }

        if (!WrittenTenants.Contains(id))
        {
            return ChildTenantLinkResult.Missing;
        }

        entry.TenantId = $"tenant-{id}";
        await EntryStore.SaveAsync(entry);

        return ChildTenantLinkResult.Linked;
    }

    private TenantHierarchyResult Record(string call)
    {
        BrokerCalls.Add(call);

        return TenantHierarchyResult.Success;
    }

    private TenantHierarchyResult ChangeState(string id, string call, ChildTenantRuntimeState from, ChildTenantRuntimeState to)
    {
        if (!States.TryGetValue(id, out var state) || state != from)
        {
            return TenantHierarchyResult.Failure($"Cannot {call} the child tenant in its state.");
        }

        SetState(id, to);

        return Record($"{call}:{id}");
    }

    private IAuditTrailManager CreateAuditTrailManager()
    {
        var manager = new Mock<IAuditTrailManager>();

        manager.Setup(value => value.RecordEventAsync(It.IsAny<AuditTrailContext<HierarchyAuditEvent>>()))
            .Returns((AuditTrailContext<HierarchyAuditEvent> context) =>
            {
                AuditEvents.Add(context);

                return Task.CompletedTask;
            });

        return manager.Object;
    }

    private IDistributedLock CreateLock()
    {
        var locker = new Mock<ILocker>();
        var distributedLock = new Mock<IDistributedLock>();

        distributedLock.Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((string key, TimeSpan timeout, TimeSpan? _) =>
            {
                LockWaits[key] = timeout;

                return HeldLocks.Contains(key) ? (null, false) : (locker.Object, true);
            });

        return distributedLock.Object;
    }

    private static ISetupService CreateSetupService()
    {
        var setupService = new Mock<ISetupService>();

        setupService.Setup(value => value.GetSetupRecipesAsync()).ReturnsAsync(
        [
            new RecipeDescriptor { Name = "Retail", DisplayName = "Retail store", Description = "A shop." },
            new RecipeDescriptor { Name = "Blog", DisplayName = "Blog", Description = "A blog." },
        ]);

        return setupService.Object;
    }

    private static UserManager<IUser> CreateUserManager()
    {
        var userStore = new Mock<IUserStore<IUser>>();
        var userManager = new Mock<UserManager<IUser>>(userStore.Object, null, null, null, null, null, null, null, null);
        var ana = new User { UserId = "user-ana", UserName = "ana", Email = "ana@example.com" };

        userManager.Setup(value => value.FindByNameAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => string.Equals(name, "ana", StringComparison.OrdinalIgnoreCase) ? ana : null);
        userManager.Setup(value => value.FindByEmailAsync(It.IsAny<string>()))
            .ReturnsAsync((string email) => string.Equals(email, "ana@example.com", StringComparison.OrdinalIgnoreCase) ? ana : null);

        return userManager.Object;
    }

    private static IRoleService CreateRoleService()
    {
        var roleService = new Mock<IRoleService>();

        roleService.Setup(value => value.GetRolesAsync()).ReturnsAsync(
            new[] { "Administrator", "Support", "Anonymous", "Authenticated" }.Select(name => (IRole)new TestRole(name)).ToList());

        return roleService.Object;
    }

    private sealed class TestRole : IRole
    {
        public TestRole(string name)
        {
            RoleName = name;
        }

        public string RoleName { get; }

        public string RoleDescription => null;
    }

    private sealed class FakeProvisioner : IChildTenantDatabaseProvisioner
    {
        public bool CanProvision(ChildDatabaseProvisioningContext context)
            => context.Strategy == ChildDatabaseStrategy.SqlitePerChild;

        public Task<ChildDatabaseProvisioningResult> ProvisionAsync(ChildDatabaseProvisioningContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(new ChildDatabaseProvisioningResult
            {
                DatabaseProvider = "Sqlite",
                ConnectionString = "Data Source=secret-canary.db;Password=hunter2",
                DatabaseName = "secret-canary",
            });

        public Task DeprovisionAsync(ChildDatabaseProvisioningContext context, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
