using System.Text.Json;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.AI;
using CrestApps.OrchardCore.Users.AI.Audiences;
using CrestApps.OrchardCore.Users.Core.Audiences;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Users.AI;

/// <summary>
/// The audience tools need <c>ManageUserAudiences</c> and a signed-in caller, save through the audience editor's rules
/// (a value given by its text becomes its id, an unknown value is refused, a module's audience is never changed),
/// refuse to delete an audience something uses, page the people of an audience and explain one person's membership
/// rule by rule.
/// </summary>
public sealed class AudienceToolTests
{
    private readonly InMemoryDocumentManager<UserAudiencesDocument> _documents = new();
    private readonly List<User> _users =
    [
        new() { UserId = "ana", UserName = "ana", Email = "ana@example.com" },
        new() { UserId = "ben", UserName = "ben", Email = "ben@example.com" },
        new() { UserId = "cid", UserName = "cid", Email = "cid@example.com" },
    ];

    public static TheoryData<string> Tools =>
    [
        ListUserAudiencesTool.TheName,
        ListAudienceRuleOptionsTool.TheName,
        SaveUserAudienceTool.TheName,
        DeleteUserAudienceTool.TheName,
        ListAudienceMembersTool.TheName,
        CheckAudienceMembershipTool.TheName,
    ];

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Arrange
        await SeedAsync();
        var services = Build(signedIn: false);

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName));

        // Assert
        Assert.Equal(UsersAIToolBase.NotAllowedMessage, result);
        Assert.NotNull((await _documents.GetOrCreateImmutableAsync()).Find("field"));
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_NeedsManageUserAudiences(string toolName)
    {
        // Arrange
        await SeedAsync();
        var services = Build(authorize: (permission, _) => permission.Name != "ManageUserAudiences");

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName));

        // Assert
        Assert.Equal(UsersAIToolBase.NotAllowedMessage, result);
        Assert.Contains(services.GetRequiredService<FakeAuthorizationService>().Checks, check => check.Permission == "ManageUserAudiences");
        Assert.NotNull((await _documents.GetOrCreateImmutableAsync()).Find("field"));
    }

    [Fact]
    public async Task SaveUserAudience_CreatesAnAudience_AndTurnsAValueTextIntoItsId()
    {
        // Arrange
        var services = Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SaveUserAudienceTool.TheName, services, new()
        {
            ["name"] = "field-people",
            ["displayName"] = "Field people",
            ["join"] = "Any",
            ["rules"] = Element(new[] { new { source = "team", values = new[] { "Field team" } } }),
        }));

        // Assert
        var saved = (await _documents.GetOrCreateImmutableAsync()).Find("field-people");

        Assert.Equal("created", json.GetProperty("saved").GetString());
        Assert.Equal(2, json.GetProperty("memberCount").GetInt32());
        Assert.NotNull(saved);
        Assert.Equal("Field people", saved.DisplayName);
        Assert.Equal(UserAudienceJoin.Any, saved.Join);
        var rule = Assert.Single(saved.Rules);
        Assert.Equal("Team", rule.Source);
        Assert.Equal(["field"], rule.Values);
    }

    [Fact]
    public async Task SaveUserAudience_RefusesAnUnknownValue_ANewAudienceWithoutRulesOrName_AndAModuleAudience()
    {
        // Arrange
        var services = Build();

        // Act
        var unknownValue = await InvokeAsync(SaveUserAudienceTool.TheName, services, new()
        {
            ["name"] = "typo",
            ["displayName"] = "Typo",
            ["rules"] = Element(new[] { new { source = "Team", values = new[] { "Feild" } } }),
        });
        var unknownSource = await InvokeAsync(SaveUserAudienceTool.TheName, services, new()
        {
            ["name"] = "nosource",
            ["displayName"] = "No source",
            ["rules"] = Element(new[] { new { source = "Nope", values = Array.Empty<string>() } }),
        });
        var noRules = await InvokeAsync(SaveUserAudienceTool.TheName, services, new() { ["name"] = "empty", ["displayName"] = "Empty" });
        var noName = await InvokeAsync(SaveUserAudienceTool.TheName, services, new()
        {
            ["name"] = "nameless",
            ["rules"] = Element(new[] { new { source = "Team", values = new[] { "field" } } }),
        });
        var module = await InvokeAsync(SaveUserAudienceTool.TheName, services, new()
        {
            ["name"] = "Staff",
            ["displayName"] = "Staff",
            ["rules"] = Element(new[] { new { source = "Team", values = new[] { "field" } } }),
        });

        // Assert
        Assert.StartsWith("Nothing was saved", unknownValue);
        Assert.Contains("listAudienceRuleOptions", unknownValue);
        Assert.StartsWith("Nothing was saved", unknownSource);
        Assert.StartsWith("Nothing was saved", noRules);
        Assert.Equal("Nothing was saved: The name is required.", noName);
        Assert.Contains("module", module);
        Assert.Empty((await _documents.GetOrCreateImmutableAsync()).Audiences);
    }

    [Fact]
    public async Task SaveUserAudience_ChangesOnlyTheFieldsGiven()
    {
        // Arrange
        await SeedAsync();
        var services = Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SaveUserAudienceTool.TheName, services, new()
        {
            ["name"] = "FIELD",
            ["displayName"] = "Field crew",
        }));

        // Assert
        var saved = (await _documents.GetOrCreateImmutableAsync()).Find("field");

        Assert.Equal("updated", json.GetProperty("saved").GetString());
        Assert.Equal("field", saved.Name);
        Assert.Equal("Field crew", saved.DisplayName);
        Assert.Equal("Everyone in the field", saved.Description);
        Assert.Equal(["field"], Assert.Single(saved.Rules).Values);
    }

    [Fact]
    public async Task DeleteUserAudience_IsRefusedWhileUsed_AndForAModuleAudience_AndDeletesOtherwise()
    {
        // Arrange
        await SeedAsync();
        await SaveAsync(new UserAudienceDefinition { Name = "used", DisplayName = "Used", Rules = [new() { Source = "Team", Values = ["office"] }] });
        var services = Build();

        // Act
        var used = await InvokeAsync(DeleteUserAudienceTool.TheName, services, new() { ["audience"] = "used" });
        var module = await InvokeAsync(DeleteUserAudienceTool.TheName, services, new() { ["audience"] = "Staff" });
        var deleted = AgentToolTestContext.ReadJson(await InvokeAsync(DeleteUserAudienceTool.TheName, services, new() { ["audience"] = "Field people" }));

        // Assert
        Assert.Equal("Nothing was deleted: the audience is used by the required learning rule 'Safety'. Change those first.", used);
        Assert.StartsWith("Nothing was deleted", module);
        Assert.True(deleted.GetProperty("deleted").GetBoolean());

        var document = await _documents.GetOrCreateImmutableAsync();

        Assert.Null(document.Find("field"));
        Assert.NotNull(document.Find("used"));
    }

    [Fact]
    public async Task ListAudienceMembers_PagesThePeople()
    {
        // Arrange
        await SeedAsync();
        var services = Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListAudienceMembersTool.TheName, services, new() { ["audience"] = "field", ["take"] = 1 }));

        // Assert
        Assert.Equal(2, json.GetProperty("total").GetInt32());
        Assert.True(json.GetProperty("more").GetBoolean());
        var member = Assert.Single(json.GetProperty("members").EnumerateArray().ToList());
        Assert.Equal("ana", member.GetProperty("userName").GetString());
        Assert.Equal("ana@example.com", member.GetProperty("email").GetString());
    }

    [Fact]
    public async Task CheckAudienceMembership_SaysWhichRulesThePersonMatches()
    {
        // Arrange
        await SaveAsync(new UserAudienceDefinition
        {
            Name = "field-veterans",
            DisplayName = "Field veterans",
            Join = UserAudienceJoin.All,
            Rules = [new() { Source = "Team", Values = ["field"] }, new() { Source = "Hired", Number = 30 }],
        });
        var services = Build();

        // Act
        var ben = AgentToolTestContext.ReadJson(await InvokeAsync(CheckAudienceMembershipTool.TheName, services, new() { ["audience"] = "Field veterans", ["user"] = "ben@example.com" }));
        var ana = AgentToolTestContext.ReadJson(await InvokeAsync(CheckAudienceMembershipTool.TheName, services, new() { ["audience"] = "field-veterans", ["user"] = "ana" }));
        var nobody = await InvokeAsync(CheckAudienceMembershipTool.TheName, services, new() { ["audience"] = "field-veterans", ["user"] = "zoe" });

        // Assert
        Assert.False(ben.GetProperty("isMember").GetBoolean());
        Assert.Equal([true, false], ben.GetProperty("rules").EnumerateArray().Select(rule => rule.GetProperty("matches").GetBoolean()));
        Assert.Equal("Field team", ben.GetProperty("rules")[0].GetProperty("rule").GetProperty("values")[0].GetProperty("text").GetString());
        Assert.True(ana.GetProperty("isMember").GetBoolean());
        Assert.StartsWith("Nothing was checked", nobody);
    }

    [Fact]
    public async Task ListUserAudiences_ListsBothKinds_AndOneAudiencesRules()
    {
        // Arrange
        await SeedAsync();
        var services = Build();

        // Act
        var all = AgentToolTestContext.ReadJson(await InvokeAsync(ListUserAudiencesTool.TheName, services, []));
        var one = AgentToolTestContext.ReadJson(await InvokeAsync(ListUserAudiencesTool.TheName, services, new() { ["audience"] = "field" }));

        // Assert
        var audiences = all.GetProperty("audiences").EnumerateArray().ToList();

        Assert.Contains(audiences, audience => audience.GetProperty("name").GetString() == "Staff" && audience.GetProperty("madeIn").GetString() == "code");
        Assert.Contains(audiences, audience => audience.GetProperty("name").GetString() == "field" && audience.GetProperty("madeIn").GetString() == "admin");
        Assert.Equal("All", one.GetProperty("join").GetString());
        Assert.Equal("field", one.GetProperty("rules")[0].GetProperty("values")[0].GetProperty("value").GetString());
    }

    [Fact]
    public async Task ListAudienceRuleOptions_ListsTheSourcesAndTheirValues()
    {
        // Arrange
        var services = Build();

        // Act
        var all = AgentToolTestContext.ReadJson(await InvokeAsync(ListAudienceRuleOptionsTool.TheName, services, []));
        var team = AgentToolTestContext.ReadJson(await InvokeAsync(ListAudienceRuleOptionsTool.TheName, services, new() { ["source"] = "team", ["search"] = "off" }));
        var unknown = await InvokeAsync(ListAudienceRuleOptionsTool.TheName, services, new() { ["source"] = "Nope" });

        // Assert
        Assert.Equal(2, all.GetProperty("sources").GetArrayLength());
        var source = Assert.Single(team.GetProperty("sources").EnumerateArray().ToList());
        Assert.Equal("office", Assert.Single(source.GetProperty("values").EnumerateArray().ToList()).GetProperty("value").GetString());
        Assert.StartsWith("No audience rule source", unknown);
    }

    private async Task SeedAsync()
        => await SaveAsync(new UserAudienceDefinition
        {
            Name = "field",
            DisplayName = "Field people",
            Description = "Everyone in the field",
            Rules = [new() { Source = "Team", Values = ["field"] }],
        });

    private async Task SaveAsync(UserAudienceDefinition definition)
    {
        var document = await _documents.GetOrCreateMutableAsync();

        document.Audiences.Add(definition);
        await _documents.UpdateAsync(document);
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

        var staff = new Mock<IUserAudienceProvider>();
        staff.SetupGet(provider => provider.Name).Returns("Staff");
        services.AddSingleton(staff.Object);

        services.AddSingleton<IUserAudienceRuleSource>(new FixedSource("Team", ("field", "Field team", ["ana", "ben"]), ("office", "Office team", ["cid"])));
        services.AddSingleton<IUserAudienceRuleSource>(new FixedSource("Hired", (null, null, ["ana", "cid"])));
        services.AddSingleton<IUserAudienceUsage>(new FixedUsage("used", "the required learning rule 'Safety'"));
        services.AddScoped<IUserAudienceService>(provider => new DefaultUserAudienceService(
            _documents,
            provider.GetServices<IUserAudienceProvider>(),
            provider.GetServices<IUserAudienceRuleSource>(),
            provider.GetRequiredService<UserManager<IUser>>(),
            Mock.Of<global::YesSql.ISession>(),
            new PassThroughStringLocalizer<DefaultUserAudienceService>()));
        services.AddScoped(provider => new UserAudienceEditor(
            provider.GetRequiredService<IUserAudienceService>(),
            provider.GetServices<IUserAudienceUsage>(),
            new PassThroughStringLocalizer<UserAudienceEditor>()));

        return services.BuildServiceProvider();
    }

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            SaveUserAudienceTool.TheName => new() { ["name"] = "field", ["displayName"] = "Renamed" },
            DeleteUserAudienceTool.TheName or ListAudienceMembersTool.TheName => new() { ["audience"] = "field" },
            CheckAudienceMembershipTool.TheName => new() { ["audience"] = "field", ["user"] = "ana" },
            _ => [],
        };

    private static JsonElement Element(object value)
        => JsonSerializer.SerializeToElement(value);

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
        => AgentToolTestContext.InvokeAsync(CreateTool(toolName), services, arguments);

    private static AIFunction CreateTool(string toolName)
        => toolName switch
        {
            ListUserAudiencesTool.TheName => new ListUserAudiencesTool(),
            ListAudienceRuleOptionsTool.TheName => new ListAudienceRuleOptionsTool(),
            SaveUserAudienceTool.TheName => new SaveUserAudienceTool(),
            DeleteUserAudienceTool.TheName => new DeleteUserAudienceTool(),
            ListAudienceMembersTool.TheName => new ListAudienceMembersTool(),
            CheckAudienceMembershipTool.TheName => new CheckAudienceMembershipTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };


    private sealed class FixedSource : IUserAudienceRuleSource
    {
        private readonly (string Value, string Text, string[] UserIds)[] _values;

        public FixedSource(string name, params (string Value, string Text, string[] UserIds)[] values)
        {
            Name = name;
            _values = values;
        }

        public string Name { get; }

        public LocalizedString DisplayName => new(Name, Name);

        public LocalizedString NumberLabel => Name == "Hired" ? new("Days", "Days since hire") : null;

        public Task<IReadOnlyList<UserAudienceRuleOption>> GetOptionsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<UserAudienceRuleOption>>([.. _values.Where(value => value.Value is not null).Select(value => new UserAudienceRuleOption(value.Value, value.Text))]);

        public Task<IReadOnlyCollection<string>> ResolveUserIdsAsync(UserAudienceRule rule, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyCollection<string>>(_values
                .Where(value => value.Value is null || rule.Values.Contains(value.Value))
                .SelectMany(value => value.UserIds)
                .ToHashSet());
    }

    private sealed class FixedUsage : IUserAudienceUsage
    {
        private readonly string _audience;
        private readonly string _use;

        public FixedUsage(string audience, string use)
        {
            _audience = audience;
            _use = use;
        }

        public Task<IReadOnlyList<string>> ListUsesAsync(string audienceName, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(string.Equals(audienceName, _audience, StringComparison.OrdinalIgnoreCase) ? [_use] : []);
    }
}
