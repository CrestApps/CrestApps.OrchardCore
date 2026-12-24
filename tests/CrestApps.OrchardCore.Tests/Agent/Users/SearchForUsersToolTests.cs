using System.Text.Json;
using CrestApps.OrchardCore.AI.Agent.Users;
using OrchardCore.Users.Models;
using YesSql.Filters.Nodes;
using YesSql.Filters.Query;

namespace CrestApps.OrchardCore.Tests.Agent.Users;

/// <summary>
/// The search tool finds users by a text through the filter parser of the Users admin page, and returns the fields a
/// user list may show, never the stored user.
/// </summary>
public sealed class SearchForUsersToolTests
{
    /// <summary>
    /// The properties of a stored user a search result may show, by the name the result gives them. Every other property
    /// of <see cref="User"/>, also one Orchard Core adds later, must stay out.
    /// </summary>
    private static readonly Dictionary<string, string> _shownProperties = new(StringComparer.Ordinal)
    {
        [nameof(User.UserId)] = "userId",
        [nameof(User.UserName)] = "userName",
        [nameof(User.Email)] = "email",
        [nameof(User.RoleNames)] = "roles",
        [nameof(User.IsEnabled)] = "enabled",
    };

    [Fact]
    public async Task InvokeAsync_ReturnsOnlyTheFieldsAListMayShow()
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        harness.QueryResult = [harness.Jane];

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SearchForUsersTool(), services, new()
        {
            ["term"] = "jane",
        });

        // Assert
        var user = Assert.Single(AgentToolTestContext.ReadJson(result).GetProperty("users").EnumerateArray());

        Assert.Equal("user-jane", user.GetProperty("userId").GetString());
        Assert.Equal("jane", user.GetProperty("userName").GetString());
        Assert.Equal("jane@contoso.com", user.GetProperty("email").GetString());
        Assert.Equal("Editor", Assert.Single(user.GetProperty("roles").EnumerateArray()).GetString());
        Assert.True(user.GetProperty("enabled").GetBoolean());
        Assert.Equal(_shownProperties.Values.Order(StringComparer.Ordinal), user.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(UserRoleToolHarness.Canary, result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_ShowsNoOtherPropertyOfTheStoredUser()
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        using var services = harness.Build();

        var hiddenProperties = typeof(User).GetProperties()
            .Select(property => property.Name)
            .Where(name => !_shownProperties.ContainsKey(name))
            .ToList();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SearchForUsersTool(), services, new()
        {
            ["term"] = "contoso",
        });

        // Assert
        var names = GetPropertyNames(AgentToolTestContext.ReadJson(result)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains(nameof(User.PasswordHash), hiddenProperties);
        Assert.Contains(nameof(User.SecurityStamp), hiddenProperties);
        Assert.Contains(nameof(User.UserTokens), hiddenProperties);
        Assert.Contains("userId", names);
        Assert.All(hiddenProperties, property => Assert.DoesNotContain(property, names));
        Assert.DoesNotContain(UserRoleToolHarness.Canary, result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("jane", "jane")]
    [InlineData("jane doe", "jane doe")]
    [InlineData("status:Disabled", "status:Disabled")]
    [InlineData("role:Administrator sort:Email", "role:Administrator sort:Email")]
    [InlineData("jane OR root", "jane OR root")]
    [InlineData("jane\" status:Disabled", "jane status:Disabled")]
    [InlineData("CONTOSO\\jane", "CONTOSO\\jane")]
    public async Task InvokeAsync_SearchesForTheTermAsPlainText(string term, string expectedText)
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        harness.QueryResult = [harness.Jane];

        using var services = harness.Build();

        // Act
        await AgentToolTestContext.InvokeAsync(new SearchForUsersTool(), services, new()
        {
            ["term"] = term,
        });

        // Assert
        var (termName, text) = ReadFilter(Assert.Single(harness.QueriedFilters));

        Assert.Equal("name", termName);
        Assert.Equal(expectedText, text);
    }

    [Fact]
    public async Task InvokeAsync_WhenNoUserNameHasTheText_SearchesTheEmail()
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        harness.FindUsers = filter => ReadFilter(filter).TermName == "email"
            ? [harness.Sam]
            : [];

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SearchForUsersTool(), services, new()
        {
            ["term"] = "fabrikam.com",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal([("name", "fabrikam.com"), ("email", "fabrikam.com")], harness.QueriedFilters.Select(ReadFilter));
        Assert.Equal("user-sam", Assert.Single(json.GetProperty("users").EnumerateArray()).GetProperty("userId").GetString());
        Assert.Equal(1, json.GetProperty("usersCount").GetInt32());
        Assert.Equal(1, json.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    public async Task InvokeAsync_WhenNobodyMatches_ReturnsNoUser()
    {
        // Arrange
        var harness = new UserRoleToolHarness
        {
            QueryResult = [],
        };

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SearchForUsersTool(), services, new()
        {
            ["term"] = "nobody",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Empty(json.GetProperty("users").EnumerateArray());
        Assert.Equal(0, json.GetProperty("usersCount").GetInt32());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("\"\"")]
    public async Task InvokeAsync_WithoutAText_QueriesNothing(string term)
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SearchForUsersTool(), services, new()
        {
            ["term"] = term,
        });

        // Assert
        Assert.StartsWith("Unable to find a term argument", result, StringComparison.Ordinal);
        Assert.Empty(harness.QueriedFilters);
    }

    private static (string TermName, string Text) ReadFilter(QueryFilterResult<User> filter)
    {
        var term = Assert.IsAssignableFrom<TermOperationNode>(Assert.Single(filter));

        return (term.TermName, Assert.IsType<UnaryNode>(term.Operation).Value);
    }

    private static IEnumerable<string> GetPropertyNames(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().SelectMany(property => GetPropertyNames(property.Value).Prepend(property.Name)),
            JsonValueKind.Array => element.EnumerateArray().SelectMany(GetPropertyNames),
            _ => [],
        };
    }
}
