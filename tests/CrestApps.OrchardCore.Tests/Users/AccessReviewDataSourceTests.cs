using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Tests.Architecture.Isolation;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.AccessReview;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.AuditTrail.Indexes;
using OrchardCore.AuditTrail.Models;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Indexes;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Users;

/// <summary>
/// The access review data source (WP16-T06): only a holder of View Access Review reads it; it lists each user's roles,
/// what granted them and their last sign-in from the Audit Trail, each role's permissions and the memberships every
/// <see cref="IAccessReviewSource"/> gives; and it never shows a password hash, security stamp or token.
/// </summary>
public sealed class AccessReviewDataSourceTests
{
    private const string Secret = "do-not-show-this-secret";

    [Fact]
    public async Task NoIsolationWorldUser_ReadsTheAccessReview_ItNeedsViewAccessReview()
    {
        await using var world = await IsolationWorld.CreateAsync();
        await using var fixture = await Fixture.CreateAsync();

        await fixture.AddUserAsync("staff-a", roles: ["Staff"]);

        // Staff hold ticket, agreement, project and resource-plan permissions, and portal users hold none: neither
        // sees a data set, a schema or a row.
        var probed = world.Users.Select(user => user.Principal).Append(CalendarTestHarness.User("user-admin", "ManageUsers", "ViewUsers", "ManageRoles"));

        foreach (var principal in probed)
        {
            await fixture.RunAsync(async services =>
            {
                var source = services.GetRequiredService<AccessReviewDataSource>();
                var context = new DataSourceContext { User = principal };

                Assert.Empty(await source.GetDataSetsAsync(context, TestContext.Current.CancellationToken));

                foreach (var name in DataSetNames)
                {
                    Assert.Null(await source.GetSchemaAsync(name, context, TestContext.Current.CancellationToken));
                    Assert.Empty((await ReadAsync(source, name, principal)).Rows);
                }
            });
        }

        // Without a signed-in user, nothing either.
        await fixture.RunAsync(async services =>
        {
            var source = services.GetRequiredService<AccessReviewDataSource>();

            Assert.Empty(await source.GetDataSetsAsync(new DataSourceContext(), TestContext.Current.CancellationToken));
        });
    }

    [Fact]
    public async Task Reviewer_ReadsEveryUser_WithRolesGrantsAndLastSignIn_AndNoSecret()
    {
        await using var fixture = await Fixture.CreateAsync();

        await fixture.AddUserAsync("u-alice", roles: ["Staff", "Billing"], enabled: true, twoFactor: true);
        await fixture.AddUserAsync("u-bob", roles: [], enabled: false);
        await fixture.AddSignInAsync("u-alice", Fixture.Now.AddDays(-3));
        await fixture.AddSignInAsync("u-alice", Fixture.Now.AddDays(-1));

        // A failed sign-in and another user's sign-in are not Alice's last sign-in.
        await fixture.AddAuditEventAsync("u-alice", "User", "LogInFailed", Fixture.Now);
        await fixture.AddAuditEventAsync("u-alice", "Content", "LoggedIn", Fixture.Now);
        fixture.Grants["u-alice"] = [new RoleGrant { RoleName = "Billing", Source = "Subscription", SourceId = "sub-1" }];

        var table = await fixture.RunAsync(services => ReadAsync(services.GetRequiredService<AccessReviewDataSource>(), AccessReviewUsersDataSet.DataSetName, Fixture.Reviewer));
        var alice = Row(table, "UserId", "u-alice");
        var bob = Row(table, "UserId", "u-bob");

        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("u-alice@example.com", Cell(table, alice, "Email"));
        Assert.Equal(true, Cell(table, alice, "Enabled"));
        Assert.Equal(true, Cell(table, alice, "TwoFactorEnabled"));
        Assert.Equal("Staff, Billing", Cell(table, alice, "Roles"));
        Assert.Equal("Billing (Subscription)", Cell(table, alice, "RoleGrants"));
        Assert.Equal(Fixture.Now.AddDays(-1), Convert.ToDateTime(Cell(table, alice, "LastSignInUtc"), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(false, Cell(table, bob, "Enabled"));
        Assert.Null(Cell(table, bob, "LastSignInUtc"));
        Assert.Null(Cell(table, bob, "Roles"));

        AssertNoSecret(table);
    }

    [Fact]
    public async Task WithoutTheAuditTrail_TheLastSignInIsEmpty()
    {
        await using var fixture = await Fixture.CreateAsync(auditTrail: false);

        await fixture.AddUserAsync("u-alice", roles: ["Staff"]);
        await fixture.AddSignInAsync("u-alice", Fixture.Now);

        var table = await fixture.RunAsync(services => ReadAsync(services.GetRequiredService<AccessReviewDataSource>(), AccessReviewUsersDataSet.DataSetName, Fixture.Reviewer));

        Assert.Null(Cell(table, Row(table, "UserId", "u-alice"), "LastSignInUtc"));
    }

    [Fact]
    public async Task Reviewer_ReadsUsersPastOnePage()
    {
        await using var fixture = await Fixture.CreateAsync();

        for (var i = 0; i < 230; i++)
        {
            await fixture.AddUserAsync($"u-{i:D3}", roles: []);
        }

        var table = await fixture.RunAsync(services => ReadAsync(services.GetRequiredService<AccessReviewDataSource>(), AccessReviewUsersDataSet.DataSetName, Fixture.Reviewer, maxRows: 1000));

        Assert.Equal(230, table.Rows.Select(row => row[Index(table, "UserId")]).Distinct().Count());
    }

    [Fact]
    public async Task RolePermissions_ListEachGrantedPermission_AndTheAdministratorGrantsEverything()
    {
        await using var fixture = await Fixture.CreateAsync();

        var table = await fixture.RunAsync(services => ReadAsync(services.GetRequiredService<AccessReviewDataSource>(), AccessReviewRolePermissionsDataSet.DataSetName, Fixture.Reviewer));
        var permission = Index(table, "Permission");
        var role = Index(table, "RoleName");

        var administrator = Assert.Single(table.Rows, row => (string)row[role] == "Administrator");
        Assert.Equal(true, administrator[Index(table, "GrantsEveryPermission")]);
        Assert.Null(administrator[permission]);

        var billing = table.Rows.Where(row => (string)row[role] == "Billing").ToArray();
        Assert.Equal(["ManageInvoices", "RetiredPermission"], billing.Select(row => (string)row[permission]));

        var known = billing[0];
        Assert.Equal("Manage invoices", known[Index(table, "PermissionDescription")]);
        Assert.Equal("Invoicing", known[Index(table, "PermissionCategory")]);
        Assert.Equal(true, known[Index(table, "SecurityCritical")]);
        Assert.Equal(true, known[Index(table, "KnownPermission")]);
        Assert.Equal(false, billing[1][Index(table, "KnownPermission")]);
    }

    [Fact]
    public async Task Memberships_ComeFromEverySource_OnlyForTheUsersAsked()
    {
        await using var fixture = await Fixture.CreateAsync();

        await fixture.AddUserAsync("u-alice", roles: []);
        await fixture.AddUserAsync("u-bob", roles: []);

        var table = await fixture.RunAsync(services => ReadAsync(services.GetRequiredService<AccessReviewDataSource>(), AccessReviewMembershipsDataSet.DataSetName, Fixture.Reviewer));

        // The fake source also answers for a user that does not exist, which the data set leaves out.
        Assert.Equal(2, table.Rows.Count);
        Assert.All(table.Rows, row => Assert.Equal("Fake", row[Index(table, "Source")]));
        Assert.Equal("alice", Cell(table, Row(table, "UserId", "u-alice"), "UserName"));
        Assert.Equal("Team: u-bob", Cell(table, Row(table, "UserId", "u-bob"), "ScopeName"));
    }

    [Fact]
    public async Task ProjectMemberships_OfEachIsolationWorldUser_AreOfTheirOwnSideOnly()
    {
        await using var world = await IsolationWorld.CreateAsync();

        var memberships = await world.Harness.RunAsync(
            services => new global::CrestApps.OrchardCore.Projects.Services.ProjectAccessReviewSource(services.GetRequiredService<ISession>())
                .ListAsync(["staff-a", "staff-b", "portal-a", "portal-b", "manager-a"], TestContext.Current.CancellationToken),
            commit: false);

        Assert.Equal(
            ["manager-a project-a2 Manager", "staff-a project-a1 Manager", "staff-a project-a2 Team member", "staff-b project-b1 Manager", "staff-b project-b2 Team member"],
            memberships.Select(item => $"{item.UserId} {item.ScopeId} {item.Role}").Order(StringComparer.Ordinal));
        Assert.All(memberships, item => Assert.Equal(item.UserId[^1], item.ScopeId[^2]));
    }

    [Fact]
    public async Task TheFeature_RegistersTheDataSource_AndTheAuditTrailSignIns()
    {
        var services = new ServiceCollection();

        new global::CrestApps.OrchardCore.Users.AccessReviewStartup().ConfigureServices(services);
        Assert.Contains(services, service => service.ServiceType == typeof(IAccessReviewSignIns) && service.ImplementationType == typeof(NoAccessReviewSignIns));
        Assert.Equal(3, services.Count(service => service.ServiceType == typeof(IAccessReviewDataSet)));

        new global::CrestApps.OrchardCore.Users.AccessReviewAuditTrailStartup().ConfigureServices(services);
        Assert.Equal(typeof(AuditTrailAccessReviewSignIns), Assert.Single(services, service => service.ServiceType == typeof(IAccessReviewSignIns)).ImplementationType);

        var provider = new AccessReviewPermissionProvider();
        Assert.Contains(UserPermissions.ViewAccessReview, await provider.GetPermissionsAsync());
        Assert.Contains(provider.GetDefaultStereotypes(), stereotype => stereotype.Name == "Administrator" && stereotype.Permissions.Contains(UserPermissions.ViewAccessReview));
    }

    [Fact]
    public async Task RecipeReports_RunOverTheAccessReview()
    {
        // Arrange
        await using var fixture = await Fixture.CreateAsync();

        await fixture.AddUserAsync("u-bob", roles: [], enabled: false);
        await fixture.AddUserAsync("u-alice", roles: ["Staff"], twoFactor: true);
        await fixture.AddSignInAsync("u-alice", Fixture.Now.AddDays(-1));

        var designs = ReportRecipeDesigns.Load("CrestApps.OrchardCore.Users", AccessReviewRecipe);

        // Act
        var results = await fixture.RunAsync(services => ReportRecipeDesigns.RunAsync(
            designs,
            Fixture.Reviewer,
            Fixture.Now,
            new TestDataSourceEntry(AccessReviewDataSource.Name, services.GetRequiredService<AccessReviewDataSource>())));

        // Assert: the three reports, pinned to the menu under Reports > Security.
        Assert.Equal(["access-review-users", "access-review-role-permissions", "access-review-memberships"], designs.Select(design => design.ItemId));
        Assert.All(designs, design => Assert.True(design.ShowInAdminMenu));
        Assert.All(ReportRecipeDesigns.GroupPaths("CrestApps.OrchardCore.Users", AccessReviewRecipe), group => Assert.Equal("Security", group));

        // Users in name order, each with whether they may sign in and their second factor.
        var users = results["access-review-users"];
        Assert.Equal(2, users.Rows.Count);
        Assert.Equal("alice", ReportRecipeDesigns.Value(users, 0, "user"));
        Assert.Equal(true, ReportRecipeDesigns.Value(users, 0, "twofactor"));
        Assert.Equal("Staff", ReportRecipeDesigns.Value(users, 0, "roles"));
        Assert.Equal("bob", ReportRecipeDesigns.Value(users, 1, "user"));
        Assert.Equal(false, ReportRecipeDesigns.Value(users, 1, "enabled"));

        Assert.Contains(results["access-review-role-permissions"].Rows, row => Equals(row[results["access-review-role-permissions"].IndexOf("role")], "Administrator"));
        Assert.Equal(2, results["access-review-memberships"].Rows.Count);
    }

    [Fact]
    public void ProfessionalServicesRecipe_ShipsTheAccessReviewReports_OwnedByTheSuperUser_AndSharedWithProfessionalServicesAdministrators()
    {
        // Arrange
        var root = new DirectoryInfo(AppContext.BaseDirectory);

        while (root is not null && !File.Exists(Path.Combine(root.FullName, "CrestApps.OrchardCore.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);

        var shipped = JsonNode.Parse(File.ReadAllText(Path.Combine(root.FullName, "src", "Modules", "CrestApps.OrchardCore.Users", "Recipes", AccessReviewRecipe)))["steps"]
            .AsArray().Single(step => (string)step["name"] == "ReportDesigns")["Reports"].AsArray();
        var recipe = JsonNode.Parse(File.ReadAllText(Path.Combine(root.FullName, "src", "Modules", "CrestApps.OrchardCore.ProfessionalServices", "Recipes", "professional-services.recipe.json")))["steps"]
            .AsArray().Single(step => (string)step["name"] == "ReportDesigns");

        // Act
        var professionalServicesReports = recipe["Reports"].AsArray().Select(report => report.DeepClone().AsObject()).ToList();
        var sharedRoles = professionalServicesReports.Select(report => string.Join(",", report["sharedRoles"].AsArray().Select(role => (string)role))).ToList();

        foreach (var report in professionalServicesReports)
        {
            report.Remove("sharedRoles");
        }

        // Assert: the setup recipe's copy is the Users recipe's reports, shared with the role that holds View the access
        // review, so a new professional services site lists them under Reports > Security.
        Assert.True((bool)recipe["OwnedBySuperUser"]);
        Assert.Equal(shipped.Count, professionalServicesReports.Count);
        Assert.All(shipped.Zip(professionalServicesReports), pair => Assert.True(JsonNode.DeepEquals(pair.First, pair.Second), $"{pair.First["itemId"]} differs from the Users recipe."));
        Assert.All(sharedRoles, roles => Assert.Equal("Security Administrator", roles));
    }

    private const string AccessReviewRecipe = "access-review-report-builder-reports.recipe.json";

    private static readonly string[] DataSetNames =[AccessReviewUsersDataSet.DataSetName, AccessReviewRolePermissionsDataSet.DataSetName, AccessReviewMembershipsDataSet.DataSetName];

    private static Task<DataRowSet> ReadAsync(AccessReviewDataSource source, string dataSet, ClaimsPrincipal user, int maxRows = 500)
        => source.ReadRowsAsync(new DataSourceQuery
        {
            DataSet = dataSet,
            Fields = new HashSet<string>(StringComparer.Ordinal),
            MaxRows = maxRows,
            Context = new DataSourceContext { User = user },
        }, maxRows, TestContext.Current.CancellationToken);

    private static int Index(DataRowSet table, string field)
    {
        var index = table.Fields.Select((item, position) => (item.Name, position)).FirstOrDefault(item => item.Name == field, (null, -1)).position;

        Assert.True(index >= 0, $"The field {field} is missing.");

        return index;
    }

    private static object[] Row(DataRowSet table, string field, string value)
        => Assert.Single(table.Rows, row => Equals(row[Index(table, field)], value));

    private static object Cell(DataRowSet table, object[] row, string field)
        => row[Index(table, field)];

    private static void AssertNoSecret(DataRowSet table)
    {
        Assert.DoesNotContain(table.Fields, field =>
            field.Name.Contains("Password", StringComparison.OrdinalIgnoreCase)
            || field.Name.Contains("Stamp", StringComparison.OrdinalIgnoreCase)
            || field.Name.Contains("Token", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(table.Rows.SelectMany(row => row), cell => cell is string text && text.Contains(Secret, StringComparison.Ordinal));
    }

    /// <summary>
    /// A SQLite database with users and the Audit Trail, and the access review's services over it.
    /// </summary>
    private sealed class Fixture : IAsyncDisposable
    {
        public static readonly DateTime Now = new(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc);

        public static readonly ClaimsPrincipal Reviewer = CalendarTestHarness.User("reviewer", UserPermissions.ViewAccessReview.Name);

        private readonly string _databasePath;
        private readonly IStore _store;
        private readonly ServiceProvider _provider;

        private Fixture(string databasePath, IStore store, ServiceProvider provider)
        {
            _databasePath = databasePath;
            _store = store;
            _provider = provider;
        }

        public Dictionary<string, IReadOnlyList<RoleGrant>> Grants { get; } = new(StringComparer.Ordinal);

        public static async Task<Fixture> CreateAsync(bool auditTrail = true)
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var databasePath = Path.Combine(Path.GetTempPath(), $"access-review-{Guid.NewGuid():N}.db");
            var store = StoreFactory.Create(configuration =>
            {
                configuration.UseSqLite($"Data Source={databasePath};Pooling=False");
                configuration.ContentSerializer = new global::YesSql.Serialization.DefaultContentJsonSerializer(JOptions.Default);
            });

            store.RegisterIndexes([new TestUserIndexProvider(), new TestAuditTrailEventIndexProvider()]);
            await store.InitializeAsync(cancellationToken);
            await store.InitializeCollectionAsync(AuditTrailEvent.Collection, cancellationToken);

            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(cancellationToken);
                var schema = new SchemaBuilder(store.Configuration, transaction);

                await schema.CreateMapIndexTableAsync<UserIndex>(table => table
                    .Column<string>("UserId", column => column.WithLength(26))
                    .Column<string>("NormalizedUserName", column => column.WithLength(255))
                    .Column<string>("NormalizedEmail", column => column.WithLength(255))
                    .Column<bool>("IsEnabled")
                    .Column<bool>("IsLockoutEnabled")
                    .Column<int>("AccessFailedCount")
                    .Column<DateTime>("LockoutEndUtc"));
                await schema.CreateMapIndexTableAsync<AuditTrailEventIndex>(table => table
                    .Column<string>("EventId", column => column.WithLength(26))
                    .Column<string>("Category", column => column.WithLength(64))
                    .Column<string>("Name", column => column.WithLength(64))
                    .Column<string>("CorrelationId", column => column.WithLength(26))
                    .Column<string>("UserId", column => column.WithLength(26))
                    .Column<string>("NormalizedUserName", column => column.WithLength(255))
                    .Column<DateTime>("CreatedUtc"), AuditTrailEvent.Collection);

                await transaction.CommitAsync(cancellationToken);
            }

            var fixture = default(Fixture);
            var services = new ServiceCollection();

            services.AddSingleton(store);
            services.AddScoped(_ => store.CreateSession());
            services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThrough<>));
            services.AddSingleton<IStringLocalizerFactory, PassThroughFactory>();
            services.AddSingleton<IAuthorizationService>(new ClaimAuthorization());
            services.AddSingleton<IRoleService>(new FakeRoles());
            services.AddSingleton<IPermissionService>(new FakePermissions());
            services.AddScoped<IRoleGrantService>(_ => new FakeGrants(fixture.Grants));
            services.AddScoped<IAccessReviewSource, FakeSource>();
            services.AddScoped<IAccessReviewSignIns>(provider => auditTrail
                ? new AuditTrailAccessReviewSignIns(provider.GetRequiredService<ISession>())
                : new NoAccessReviewSignIns());
            services.AddScoped<IAccessReviewDataSet, AccessReviewUsersDataSet>();
            services.AddScoped<IAccessReviewDataSet, AccessReviewRolePermissionsDataSet>();
            services.AddScoped<IAccessReviewDataSet, AccessReviewMembershipsDataSet>();
            services.AddScoped<AccessReviewDataSource>();

            fixture = new Fixture(databasePath, store, services.BuildServiceProvider());

            return fixture;
        }

        public Task AddUserAsync(string userId, string[] roles, bool enabled = true, bool twoFactor = false)
            => RunAsync(async services =>
            {
                var name = userId.StartsWith("u-", StringComparison.Ordinal) ? userId[2..] : userId;

                await services.GetRequiredService<ISession>().SaveAsync(new User
                {
                    UserId = userId,
                    UserName = name,
                    NormalizedUserName = name.ToUpperInvariant(),
                    Email = userId + "@example.com",
                    IsEnabled = enabled,
                    TwoFactorEnabled = twoFactor,
                    RoleNames = [.. roles],
                    PasswordHash = Secret,
                    SecurityStamp = Secret,
                    ResetToken = Secret,
                    UserTokens = [new UserToken { LoginProvider = "[AspNetUserStore]", Name = "AuthenticatorKey", Value = Secret }],
                }, false, null, TestContext.Current.CancellationToken);
            });

        public Task AddSignInAsync(string userId, DateTime whenUtc)
            => AddAuditEventAsync(userId, AuditTrailAccessReviewSignIns.UserCategory, AuditTrailAccessReviewSignIns.LoggedInEvent, whenUtc);

        public Task AddAuditEventAsync(string userId, string category, string name, DateTime whenUtc)
            => RunAsync(services => services.GetRequiredService<ISession>().SaveAsync(new AuditTrailEvent
            {
                EventId = Guid.NewGuid().ToString("N")[..26],
                Category = category,
                Name = name,
                CorrelationId = userId,
                UserId = userId,
                CreatedUtc = whenUtc,
            }, false, AuditTrailEvent.Collection, TestContext.Current.CancellationToken));

        public async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
        {
            await using var scope = _provider.CreateAsyncScope();

            var result = await work(scope.ServiceProvider);

            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

            return result;
        }

        public async Task RunAsync(Func<IServiceProvider, Task> work)
            => await RunAsync(async services =>
            {
                await work(services);

                return true;
            });

        public async ValueTask DisposeAsync()
        {
            await _provider.DisposeAsync();
            _store.Dispose();

            try
            {
                File.Delete(_databasePath);
            }
            catch (IOException)
            {
                // A file another test process holds is left for the temp folder's cleanup.
            }
        }
    }

    private sealed class TestUserIndexProvider : IndexProvider<User>
    {
        public override void Describe(DescribeContext<User> context)
            => context.For<UserIndex>().Map(user => new UserIndex
            {
                UserId = user.UserId,
                NormalizedUserName = user.NormalizedUserName,
                IsEnabled = user.IsEnabled,
            });
    }

    private sealed class TestAuditTrailEventIndexProvider : IndexProvider<AuditTrailEvent>
    {
        public TestAuditTrailEventIndexProvider()
        {
            CollectionName = AuditTrailEvent.Collection;
        }

        public override void Describe(DescribeContext<AuditTrailEvent> context)
            => context.For<AuditTrailEventIndex>().Map(item => new AuditTrailEventIndex
            {
                EventId = item.EventId,
                Category = item.Category,
                Name = item.Name,
                CorrelationId = item.CorrelationId,
                UserId = item.UserId,
                CreatedUtc = item.CreatedUtc,
            });
    }

    private sealed class FakeRoles : IRoleService
    {
        public Task<IEnumerable<IRole>> GetRolesAsync()
            => Task.FromResult<IEnumerable<IRole>>(
            [
                new Role { RoleName = "Billing", RoleDescription = "Bills customers" },
                new Role { RoleName = "Administrator" },
            ]);

        public Task<IEnumerable<Claim>> GetRoleClaimsAsync(string role, CancellationToken cancellationToken = default)
            => Task.FromResult<IEnumerable<Claim>>(role == "Billing"
                ? [new Claim(Permission.ClaimType, "RetiredPermission"), new Claim(Permission.ClaimType, "ManageInvoices"), new Claim("Other", "ignored")]
                : []);

        public Task<IEnumerable<string>> GetNormalizedRoleNamesAsync()
            => Task.FromResult<IEnumerable<string>>(["BILLING", "ADMINISTRATOR"]);

        public ValueTask<bool> IsAdminRoleAsync(string role)
            => ValueTask.FromResult(role == "Administrator");
    }

    private sealed class FakePermissions : IPermissionService
    {
        private static readonly Permission _manageInvoices = new("ManageInvoices", LocalizationSource.Create<FakePermissions>("Manage invoices"), isSecurityCritical: true) { Category = "Invoicing" };

        public ValueTask<Permission> FindByNameAsync(string name)
            => ValueTask.FromResult(name == _manageInvoices.Name ? _manageInvoices : null);

        public ValueTask<IEnumerable<Permission>> GetPermissionsAsync()
            => ValueTask.FromResult<IEnumerable<Permission>>([_manageInvoices]);
    }

    private sealed class FakeGrants(Dictionary<string, IReadOnlyList<RoleGrant>> grants) : IRoleGrantService
    {
        public Task<bool> GrantAsync(string userId, string roleName, string source, string sourceId) => Task.FromResult(false);

        public Task<bool> RevokeAsync(string userId, string roleName, string source, string sourceId) => Task.FromResult(false);

        public Task<IReadOnlyList<RoleGrant>> ListAsync(string userId)
            => Task.FromResult(grants.TryGetValue(userId, out var list) ? list : (IReadOnlyList<RoleGrant>)[]);
    }

    private sealed class FakeSource : IAccessReviewSource
    {
        public string Name => "Fake";

        public Task<IReadOnlyList<AccessReviewMembership>> ListAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<AccessReviewMembership>>(
            [
                .. userIds.Select(id => new AccessReviewMembership { UserId = id, ScopeKind = "Team", ScopeId = "team-" + id, ScopeName = "Team: " + id, Role = "Member" }),
                new AccessReviewMembership { UserId = "u-nobody", ScopeKind = "Team", ScopeId = "team-x", ScopeName = "Team X" },
            ]);
    }

    private sealed class ClaimAuthorization : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(requirements.OfType<PermissionRequirement>().All(requirement => user.HasClaim(Permission.ClaimType, requirement.Permission.Name))
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => Task.FromResult(AuthorizationResult.Failed());
    }

    private sealed class PassThrough<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class PassThroughFactory : IStringLocalizerFactory
    {
        public IStringLocalizer Create(Type resourceSource) => new PassThrough<object>();

        public IStringLocalizer Create(string baseName, string location) => new PassThrough<object>();
    }
}
