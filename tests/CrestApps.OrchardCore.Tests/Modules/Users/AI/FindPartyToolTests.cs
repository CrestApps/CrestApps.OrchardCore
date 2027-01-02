using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.Users.AI;

/// <summary>
/// <c>findParty</c> searches the party directory for every kind an enabled feature provides and the user may search, and
/// when nobody of the kind asked for matches, the other ones.
/// </summary>
public sealed class FindPartyToolTests
{
    private readonly StubPartySource _customers = new(PartyKinds.Customer, ("c-1", "Northwind Traders"));
    private readonly PartyDirectory _directory;

    public FindPartyToolTests()
    {
        _directory = new PartyDirectory(
        [
            new StubPartySource(PartyKinds.User, ("u-1", "Nora North (nora@example.com)")),
            _customers,
            new StubPartySource(PartyKinds.Account, ("a-1", "Northwind"), ("a-2", "Northern Secret"), ("a-3", "North of nowhere")) { Hidden = ["a-3"] },
            new StubPartySource("Staff"),
        ]);
    }

    [Fact]
    public async Task FindParty_SearchesEveryKind()
    {
        // Arrange
        var services = CreateServices();

        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new FindPartyTool(), services, new() { ["query"] = "north" }));

        // Assert
        var items = json.GetProperty("items").EnumerateArray().ToList();

        Assert.Equal(new[] { "User:u-1", "Customer:c-1", "Account:a-1", "Account:a-2" }, items.Select(item => item.GetProperty("party").GetString()));
        Assert.Equal(new[] { "User", "Customer", "Account", "Staff" }, json.GetProperty("searchedKinds").EnumerateArray().Select(kind => kind.GetString()));
        Assert.False(json.TryGetProperty("notAllowedKinds", out _));
    }

    [Fact]
    public async Task FindParty_ThatFindsNobodyOfAKind_SearchesTheOthersTheUserMaySearch()
    {
        // Act
        var all = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new FindPartyTool(), CreateServices(), new() { ["query"] = "north", ["kind"] = "Staff" }));
        var some = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeCheckedAsync(new FindPartyTool(), CreateServices(authorize: (permission, _) => permission.Name is "ViewStaff" or "SearchUsers"), new() { ["query"] = "north", ["kind"] = "Staff" }));

        // Assert
        Assert.Equal(["User:u-1", "Customer:c-1", "Account:a-1", "Account:a-2"], Parties(all));
        Assert.Equal("No Staff matches 'north', so the other kinds were searched too: these are of another kind.", all.GetProperty("message").GetString());
        Assert.Equal(["User:u-1"], Parties(some));
        Assert.Equal(["Customer", "Account"], some.GetProperty("notAllowedKinds").EnumerateArray().Select(kind => kind.GetString()));
        Assert.Equal(1, _customers.Searches);
    }

    [Fact]
    public async Task FindParty_SearchesNothing_ForSomeoneWhoMaySearchNobody()
    {
        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new FindPartyTool(), CreateServices(authorize: (_, _) => false), new() { ["query"] = "north" });

        // Assert
        Assert.DoesNotContain("items", result, StringComparison.Ordinal);
        Assert.Equal(0, _customers.Searches);
    }

    [Fact]
    public async Task FindParty_RefusesAnUnknownKind_AndAKindNoFeatureProvides()
    {
        // Arrange
        var services = CreateServices();

        // Act
        var unknown = await AgentToolTestContext.InvokeAsync(new FindPartyTool(), services, new() { ["query"] = "north", ["kind"] = "Vendor" });
        var missing = await AgentToolTestContext.InvokeAsync(new FindPartyTool(), services, new() { ["query"] = "north", ["kind"] = "Contact" });
        var empty = await AgentToolTestContext.InvokeAsync(new FindPartyTool(), services, new() { ["kind"] = "User" });

        // Assert
        Assert.Equal("Nothing was searched: kind must be one of User, Customer, Account, Contact, Staff, not 'Vendor'.", unknown);
        Assert.Equal("Nothing was searched: no enabled feature provides Contact records on this site.", missing);
        Assert.Equal("Nothing was searched: give the name to look for in query.", empty);
    }

    [Fact]
    public void FindParty_IsRegisteredWithItsTexts_WithoutApproval_ForTheUsersFeature()
    {
        // Arrange
        var services = new ServiceCollection();
        new PartiesAIToolsStartup(new PassThroughStringLocalizer<PartiesAIToolsStartup>()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        // Act
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var feature = typeof(PartiesAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();
        var required = typeof(PartiesAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        var tool = Assert.Single(tools).Value;

        Assert.Equal(FindPartyTool.TheName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.False(string.IsNullOrWhiteSpace(tool.Category));
        Assert.True(tool.IsSelectable());
        Assert.False(tool.RequiresApproval);
        Assert.Equal(UsersConstants.Feature.Area, feature.FeatureName);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
    }

    private static string[] Parties(System.Text.Json.JsonElement answer)
        => [.. answer.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("party").GetString())];

    private ServiceProvider CreateServices(Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        services.AddSingleton<IPartyDirectory>(_directory);
        services.Configure<PartySourceOptions>(options =>
        {
            foreach (var (kind, permission) in new[] { (PartyKinds.User, "SearchUsers"), (PartyKinds.Customer, "ViewCustomers"), (PartyKinds.Account, "ListContent"), ("Staff", "ViewStaff") })
            {
                options.Kinds[kind] = new PartyKindDescriptor { Kind = kind, SearchPermission = new Permission(permission) };
            }
        });

        return services.BuildServiceProvider();
    }
}
