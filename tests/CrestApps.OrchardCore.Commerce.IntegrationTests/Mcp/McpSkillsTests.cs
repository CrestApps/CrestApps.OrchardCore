using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// The Orchard Core skills an MCP client finds on the server, each file as it is written.
/// </summary>
[Collection(McpSiteCollection.Name)]
public sealed class McpSkillsTests
{
    private const string RecipesSkill = "orchardcore-recipes";

    private readonly McpSiteFixture _site;

    public McpSkillsTests(McpSiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant)]
    [InlineData(McpSiteFixture.StatelessTenant)]
    public async Task TheServer_ListsEverySkillOfThePackage(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var directories = Directory.GetDirectories(Path.Combine(AppContext.BaseDirectory, ".agents", "skills"), "orchardcore*");

        // Act
        var names = (await ListAsync(client, "skills/list", "skills")).Select(skill => skill["frontmatter"]["name"].GetValue<string>()).ToList();

        // Assert
        Assert.NotEmpty(directories);
        Assert.Empty(directories.Select(Path.GetFileName).Except(names));
        Assert.Equal(names.Distinct(), names);
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant)]
    [InlineData(McpSiteFixture.StatelessTenant)]
    public async Task AFileOfASkill_IsReadAsItIsWritten(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var path = Path.Combine(AppContext.BaseDirectory, ".agents", "skills", RecipesSkill, "SKILL.md");

        // Act
        var answer = await client.RequestAsync("resources/read", new JsonObject { ["uri"] = $"skill://{RecipesSkill}/SKILL.md" });

        // Assert
        var content = Assert.Single(answer["result"]["contents"].AsArray());

        Assert.Equal(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), content["text"].GetValue<string>());
    }

    [Fact]
    public async Task TheFilesOfTheSkills_AreNotListedAsResources()
    {
        // Arrange
        // The lists of the other tenants are noted there for the tests of what a request stores.
        using var client = await _site.ConnectAsync(McpSiteFixture.UnauditedTenant);

        // Act
        var uris = (await ListAsync(client, "resources/list", "resources")).Select(resource => resource["uri"].GetValue<string>()).ToList();

        // Assert
        Assert.DoesNotContain(uris, uri => uri.StartsWith("skill://", StringComparison.Ordinal));
    }

    private static async Task<List<JsonNode>> ListAsync(McpSession client, string method, string property)
    {
        var items = new List<JsonNode>();
        string cursor = null;

        do
        {
            var parameters = new JsonObject();

            if (cursor is not null)
            {
                parameters["cursor"] = cursor;
            }

            var answer = await client.RequestAsync(method, parameters);
            var result = answer["result"] ?? throw new InvalidOperationException($"{method} got no result: {answer.ToJsonString()}");

            items.AddRange(result[property].AsArray());
            cursor = result["nextCursor"]?.GetValue<string>();
        }
        while (cursor is not null);

        return items;
    }
}
