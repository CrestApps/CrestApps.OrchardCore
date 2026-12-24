using System.Text.Json;
using CrestApps.OrchardCore.AI.Agent.Indexing;
using CrestApps.OrchardCore.AI.Agent.Queries;
using CrestApps.OrchardCore.AI.Agent.Search;
using CrestApps.OrchardCore.Tests.Agent.Indexing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// The tools for search indexes, searches and queries check no permission: whoever can chat with the profile may run
/// them, a visitor who is not signed in and a signed-in caller who holds no permission alike. Each JSON schema takes no argument it does not declare and describes each argument.
/// </summary>
public sealed class OrchardSearchToolCallerTests
{
    public static TheoryData<string> ToolNames =>
    [
        ListIndexProfilesTool.TheName,
        GetIndexProfileTool.TheName,
        SaveIndexProfileTool.TheName,
        SynchronizeIndexProfileTool.TheName,
        RebuildIndexProfileTool.TheName,
        DeleteIndexProfileTool.TheName,
        SearchIndexTool.TheName,
        ListQueriesTool.TheName,
        RunQueryTool.TheName,
    ];

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = CreateHarness();

        harness.SignedIn = false;

        using var services = harness.Build();

        var (tool, arguments) = CreateTool(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task InvokeAsync_WhenTheCallerHoldsNoPermission_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = CreateHarness();

        harness.Authorize = (_, _) => false;

        using var services = harness.Build();

        var (tool, arguments) = CreateTool(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task SearchIndex_WhenNobodyIsSignedIn_SearchesTheIndex()
    {
        // Arrange
        var harness = CreateHarness();

        harness.SignedIn = false;

        using var services = harness.Build();

        var (tool, arguments) = CreateTool(SearchIndexTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.NotEmpty(harness.LuceneSearch.Searches);
    }

    [Fact]
    public async Task RunQuery_ForANameThatMatchesNoQuery_SaysSo()
    {
        // Arrange
        var harness = CreateHarness();

        harness.Authorize = (_, _) => false;

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new RunQueryTool(), services, new()
        {
            ["name"] = "Missing",
        });

        // Assert
        Assert.StartsWith("The query was not run: there is no saved query named 'Missing'", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void JsonSchema_ClosesTheArgumentsAndDescribesEachOne(string toolName)
    {
        // Arrange
        var (tool, _) = CreateTool(toolName);

        // Act
        var schema = tool.JsonSchema;

        // Assert
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal(JsonValueKind.False, schema.GetProperty("additionalProperties").ValueKind);
        Assert.Equal(JsonValueKind.Array, schema.GetProperty("required").ValueKind);

        var properties = schema.GetProperty("properties").EnumerateObject().ToList();

        Assert.All(properties, property => Assert.False(string.IsNullOrWhiteSpace(property.Value.GetProperty("description").GetString())));
        Assert.All(schema.GetProperty("required").EnumerateArray(), required => Assert.Contains(properties, property => property.Name == required.GetString()));
    }

    private static SearchToolHarness CreateHarness()
    {
        var harness = new SearchToolHarness
        {
            DefaultSearchIndex = "blog",
        };

        harness.Queries.Add("RecentPosts", "Lucene", """{ "query": { "match_all": {} } }""", "blog");

        return harness;
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) CreateTool(string toolName)
    {
        return toolName switch
        {
            ListIndexProfilesTool.TheName => (new ListIndexProfilesTool(), []),
            GetIndexProfileTool.TheName => (new GetIndexProfileTool(), new() { ["index"] = "blog" }),
            SaveIndexProfileTool.TheName => (new SaveIndexProfileTool(), new() { ["name"] = "blog", ["indexedContentTypes"] = new[] { "Article" } }),
            SynchronizeIndexProfileTool.TheName => (new SynchronizeIndexProfileTool(), new() { ["indexes"] = new[] { "blog" }, ["reset"] = true }),
            RebuildIndexProfileTool.TheName => (new RebuildIndexProfileTool(), new() { ["indexes"] = new[] { "blog" } }),
            DeleteIndexProfileTool.TheName => (new DeleteIndexProfileTool(), new() { ["indexes"] = new[] { "blog" } }),
            SearchIndexTool.TheName => (new SearchIndexTool(), new() { ["terms"] = "orchard" }),
            ListQueriesTool.TheName => (new ListQueriesTool(), []),
            RunQueryTool.TheName => (new RunQueryTool(), new() { ["name"] = "RecentPosts" }),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "The tool has no test arguments."),
        };
    }
}
