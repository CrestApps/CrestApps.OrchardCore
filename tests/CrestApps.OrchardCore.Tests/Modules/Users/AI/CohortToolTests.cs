using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.AI;
using CrestApps.OrchardCore.Users.AI.Audiences;
using CrestApps.OrchardCore.Users.Core.Audiences;
using CrestApps.OrchardCore.Users.Core.Cohorts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.Users.AI;

/// <summary>
/// The cohort tools, on the real cohort service over SQLite: they need <c>ManageCohorts</c> and a signed-in caller,
/// create and rename cohorts with the service's name rules, add and remove people by user name, e-mail or id with the
/// caller as the actor the observers hear, page the members with local times and who added them, and refuse to delete
/// a cohort something uses, an audience rule included.
/// </summary>
public sealed class CohortToolTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"cohort-tools-{Guid.NewGuid():N}.db");
    private readonly InMemoryDocumentManager<UserAudiencesDocument> _audiences = new();
    private readonly List<string> _observed = [];
    private readonly List<User> _users =
    [
        new() { UserId = AgentToolTestContext.UserId, UserName = AgentToolTestContext.UserName, Email = "admin@example.com" },
        new() { UserId = "ana", UserName = "ana", Email = "ana@example.com" },
        new() { UserId = "ben", UserName = "ben", Email = "ben@example.com" },
        new() { UserId = "cid", UserName = "cid", Email = "cid@example.com" },
    ];

    private IStore _store;
    private ISession _session;
    private string _usedCohortId;

    public static TheoryData<string> Tools =>
    [
        ListCohortsTool.TheName,
        ListCohortMembersTool.TheName,
        SaveCohortTool.TheName,
        AddCohortMembersTool.TheName,
        RemoveCohortMembersTool.TheName,
        DeleteCohortTool.TheName,
    ];

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new CohortIndexProvider(), new CohortMemberIndexProvider()], UsersConstants.CohortsCollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(UsersConstants.CohortsCollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);

            await CohortsIndexSchema.CreateAsync(new SchemaBuilder(_store.Configuration, transaction));
            await transaction.CommitAsync(cancellationToken);
        }

        _session = _store.CreateSession();
    }

    public async ValueTask DisposeAsync()
    {
        await _session.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Arrange
        var services = Build(signedIn: false);
        var cohort = await SeedAsync(services);

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName));

        // Assert
        Assert.Equal(UsersAIToolBase.NotAllowedMessage, result);
        Assert.Equal(["ana"], await Cohorts(services).ListMemberIdsAsync(cohort.CohortId, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_NeedsManageCohorts(string toolName)
    {
        // Arrange
        var services = Build(authorize: (permission, _) => permission.Name != "ManageCohorts");
        var cohort = await SeedAsync(services);

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName));

        // Assert
        Assert.Equal(UsersAIToolBase.NotAllowedMessage, result);
        Assert.Contains(services.GetRequiredService<FakeAuthorizationService>().Checks, check => check.Permission == "ManageCohorts");
        Assert.NotNull(await Cohorts(services).FindByIdAsync(cohort.CohortId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SaveCohort_Creates_Renames_AndRefusesANameAnotherCohortHas()
    {
        // Arrange
        var services = Build();
        var ct = TestContext.Current.CancellationToken;

        // Act
        var created = AgentToolTestContext.ReadJson(await InvokeAsync(SaveCohortTool.TheName, services, new() { ["name"] = "Night shift", ["description"] = "Starts at 22:00" }));
        await InvokeAsync(SaveCohortTool.TheName, services, new() { ["name"] = "Day shift" });
        var clash = await InvokeAsync(SaveCohortTool.TheName, services, new() { ["cohort"] = "Night shift", ["name"] = "day shift" });
        var renamed = AgentToolTestContext.ReadJson(await InvokeAsync(SaveCohortTool.TheName, services, new() { ["cohort"] = "Night shift", ["name"] = "Late shift", ["description"] = "" }));
        var missing = await InvokeAsync(SaveCohortTool.TheName, services, new() { ["cohort"] = "Nope", ["name"] = "X" });

        // Assert
        Assert.Equal("created", created.GetProperty("saved").GetString());
        Assert.StartsWith("Nothing was saved", clash);
        Assert.Equal("updated", renamed.GetProperty("saved").GetString());
        Assert.StartsWith("Nothing was saved", missing);

        var cohort = await Cohorts(services).FindByIdAsync(created.GetProperty("cohort").GetProperty("id").GetString(), ct);

        Assert.Equal("Late shift", cohort.Name);
        Assert.Null(cohort.Description);
        Assert.Equal(2, (await Cohorts(services).PageAsync(null, 0, 10, ct)).Count);
    }

    [Fact]
    public async Task AddCohortMembers_AddsByUserNameEmailOrId_AndListsTheRest()
    {
        // Arrange
        var services = Build();
        var cohort = await SeedAsync(services);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(AddCohortMembersTool.TheName, services, new()
        {
            ["cohort"] = cohort.Name,
            ["people"] = new[] { "ben@example.com", "cid", "ana", "ghost" },
        }));

        // Assert
        Assert.Equal(["ben@example.com", "cid"], json.GetProperty("added").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(["ana"], json.GetProperty("alreadyMembers").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(["ghost"], json.GetProperty("unknown").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(["ana", "ben", "cid"], (await Cohorts(services).ListMemberIdsAsync(cohort.CohortId, TestContext.Current.CancellationToken)).Order(StringComparer.Ordinal));
        Assert.Contains("+Warehouse:ben,cid by user-1", _observed);
    }

    [Fact]
    public async Task RemoveCohortMembers_RemovesThePeopleGiven_AndListsThoseNotInIt()
    {
        // Arrange
        var services = Build();
        var cohort = await SeedAsync(services);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(RemoveCohortMembersTool.TheName, services, new()
        {
            ["cohort"] = cohort.CohortId,
            ["people"] = new[] { "ana@example.com", "ben", "ghost" },
        }));

        // Assert
        Assert.Equal(["ana@example.com"], json.GetProperty("removed").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(["ben"], json.GetProperty("notMembers").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(["ghost"], json.GetProperty("unknown").EnumerateArray().Select(item => item.GetString()));
        Assert.Empty(await Cohorts(services).ListMemberIdsAsync(cohort.CohortId, TestContext.Current.CancellationToken));
        Assert.Contains("-Warehouse:ana by user-1", _observed);
    }

    [Fact]
    public async Task ListCohortMembers_ShowsThePeople_WhoAddedThem_AndWhen()
    {
        // Arrange
        var services = Build();
        var cohort = await SeedAsync(services);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListCohortMembersTool.TheName, services, new() { ["cohort"] = "warehouse" }));

        // Assert
        Assert.Equal(1, json.GetProperty("total").GetInt32());
        var member = Assert.Single(json.GetProperty("members").EnumerateArray().ToList());
        Assert.Equal("ana", member.GetProperty("userName").GetString());
        Assert.Equal("ana@example.com", member.GetProperty("email").GetString());
        Assert.Equal(AgentToolTestContext.UserName, member.GetProperty("addedBy").GetString());
        Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$", member.GetProperty("added").GetString());
        Assert.Equal(cohort.CohortId, json.GetProperty("cohort").GetProperty("id").GetString());
    }

    [Fact]
    public async Task ListCohorts_SearchesByName_OrListsTheCohortsOfOneUser()
    {
        // Arrange
        var services = Build();
        await SeedAsync(services);
        await Cohorts(services).CreateAsync("Office", null, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var search = AgentToolTestContext.ReadJson(await InvokeAsync(ListCohortsTool.TheName, services, new() { ["query"] = "ware" }));
        var ofAna = AgentToolTestContext.ReadJson(await InvokeAsync(ListCohortsTool.TheName, services, new() { ["user"] = "ana@example.com" }));
        var unknown = await InvokeAsync(ListCohortsTool.TheName, services, new() { ["user"] = "ghost" });

        // Assert
        var found = Assert.Single(search.GetProperty("cohorts").EnumerateArray().ToList());
        Assert.Equal("Warehouse", found.GetProperty("name").GetString());
        Assert.Equal(1, found.GetProperty("memberCount").GetInt32());
        Assert.Equal("Warehouse", Assert.Single(ofAna.GetProperty("cohorts").EnumerateArray().ToList()).GetProperty("name").GetString());
        Assert.Equal("ana", ofAna.GetProperty("user").GetProperty("userName").GetString());
        Assert.StartsWith("Nothing was listed", unknown);
    }

    [Fact]
    public async Task DeleteCohort_IsRefusedWhileSomethingUsesIt_AnAudienceRuleIncluded_AndDeletesOtherwise()
    {
        // Arrange
        var services = Build();
        var ct = TestContext.Current.CancellationToken;
        var cohort = await SeedAsync(services);
        var linked = (await Cohorts(services).CreateAsync("Linked", null, cancellationToken: ct)).Cohort;
        var inRule = (await Cohorts(services).CreateAsync("In a rule", null, cancellationToken: ct)).Cohort;
        var document = await _audiences.GetOrCreateMutableAsync();

        _usedCohortId = linked.CohortId;
        document.Audiences.Add(new UserAudienceDefinition { Name = "night", DisplayName = "Night people", Rules = [new() { Source = CohortUserAudienceRuleSource.SourceName, Values = [inRule.CohortId] }] });
        await _audiences.UpdateAsync(document);

        // Act
        var usedByCourse = await InvokeAsync(DeleteCohortTool.TheName, services, new() { ["cohort"] = "Linked" });
        var usedByAudience = await InvokeAsync(DeleteCohortTool.TheName, services, new() { ["cohort"] = inRule.CohortId });
        var deleted = AgentToolTestContext.ReadJson(await InvokeAsync(DeleteCohortTool.TheName, services, new() { ["cohort"] = "Warehouse" }));

        // Assert
        Assert.Equal("Nothing was deleted: The cohort is used by the course 'Forklift basics'. Change those first.", usedByCourse);
        Assert.Equal("Nothing was deleted: The cohort is used by the audience 'Night people'. Change those first.", usedByAudience);
        Assert.True(deleted.GetProperty("deleted").GetBoolean());
        Assert.Null(await Cohorts(services).FindByIdAsync(cohort.CohortId, ct));
        Assert.Empty(await Cohorts(services).ListMemberIdsAsync(cohort.CohortId, ct));
        Assert.NotNull(await Cohorts(services).FindByIdAsync(linked.CohortId, ct));
        Assert.NotNull(await Cohorts(services).FindByIdAsync(inRule.CohortId, ct));
    }

    private static ICohortService Cohorts(IServiceProvider services)
        => services.GetRequiredService<ICohortService>();

    private static async Task<Cohort> SeedAsync(IServiceProvider services)
    {
        var ct = TestContext.Current.CancellationToken;
        var cohort = (await Cohorts(services).CreateAsync("Warehouse", null, cancellationToken: ct)).Cohort;

        await Cohorts(services).AddMembersAsync(cohort.CohortId, ["ana"], AgentToolTestContext.UserId, ct);

        return cohort;
    }

    private ServiceProvider Build(bool signedIn = true, Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(manager => manager.FindByIdAsync(It.IsAny<string>())).ReturnsAsync((string id) => _users.FirstOrDefault(user => user.UserId == id));
        userManager.Setup(manager => manager.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((string name) => _users.FirstOrDefault(user => string.Equals(user.UserName, name, StringComparison.OrdinalIgnoreCase)));
        userManager.Setup(manager => manager.FindByEmailAsync(It.IsAny<string>())).ReturnsAsync((string email) => _users.FirstOrDefault(user => string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase)));
        userManager.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserId);
        userManager.Setup(manager => manager.GetEmailAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).Email);
        services.AddSingleton(userManager.Object);

        var clock = new Mock<IClock>();
        clock.SetupGet(item => item.UtcNow).Returns(() => DateTime.UtcNow);

        var cohortService = new DefaultCohortService(
            _session,
            [new RecordingObserver(_observed)],
            [new FixedUsage(() => _usedCohortId), new AudienceCohortUsage(_audiences, new PassThroughStringLocalizer<AudienceCohortUsage>())],
            userManager.Object,
            clock.Object,
            new PassThroughStringLocalizer<DefaultCohortService>());

        services.AddSingleton<ICohortService>(cohortService);

        return services.BuildServiceProvider();
    }

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            SaveCohortTool.TheName => new() { ["cohort"] = "Warehouse", ["name"] = "Renamed" },
            AddCohortMembersTool.TheName => new() { ["cohort"] = "Warehouse", ["people"] = new[] { "ben" } },
            RemoveCohortMembersTool.TheName => new() { ["cohort"] = "Warehouse", ["people"] = new[] { "ana" } },
            DeleteCohortTool.TheName or ListCohortMembersTool.TheName => new() { ["cohort"] = "Warehouse" },
            _ => [],
        };

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
        => AgentToolTestContext.InvokeAsync(CreateTool(toolName), services, arguments);

    private static AIFunction CreateTool(string toolName)
        => toolName switch
        {
            ListCohortsTool.TheName => new ListCohortsTool(),
            ListCohortMembersTool.TheName => new ListCohortMembersTool(),
            SaveCohortTool.TheName => new SaveCohortTool(),
            AddCohortMembersTool.TheName => new AddCohortMembersTool(),
            RemoveCohortMembersTool.TheName => new RemoveCohortMembersTool(),
            DeleteCohortTool.TheName => new DeleteCohortTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };

    private sealed class RecordingObserver : ICohortMembershipObserver
    {
        private readonly List<string> _calls;

        public RecordingObserver(List<string> calls)
        {
            _calls = calls;
        }

        public Task MembersAddedAsync(Cohort cohort, IReadOnlyList<string> userIds, string actor, CancellationToken cancellationToken = default)
        {
            _calls.Add($"+{cohort.Name}:{string.Join(',', userIds.Order(StringComparer.Ordinal))} by {actor}");

            return Task.CompletedTask;
        }

        public Task MembersRemovedAsync(Cohort cohort, IReadOnlyList<string> userIds, string actor, CancellationToken cancellationToken = default)
        {
            _calls.Add($"-{cohort.Name}:{string.Join(',', userIds.Order(StringComparer.Ordinal))} by {actor}");

            return Task.CompletedTask;
        }
    }

    private sealed class FixedUsage : ICohortUsage
    {
        private readonly Func<string> _usedCohortId;

        public FixedUsage(Func<string> usedCohortId)
        {
            _usedCohortId = usedCohortId;
        }

        public Task<IReadOnlyList<string>> ListUsesAsync(string cohortId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(cohortId == _usedCohortId() ? ["the course 'Forklift basics'"] : []);
    }
}
