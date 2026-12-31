using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// Who a tool runs for when an MCP client calls it: the caller of that request, with the permissions they have now, in
/// their tenant and language, for as long as the call runs.
/// </summary>
[Collection(McpSiteCollection.Name)]
public sealed class McpToolCallerTests
{
    private readonly McpSiteFixture _site;

    public McpToolCallerTests(McpSiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant)]
    [InlineData(McpSiteFixture.StatelessTenant)]
    public async Task ATool_RunsForTheRequestsCaller_InItsTenantAndLanguage(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant, language: "fr-FR");

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "caller" });

        // Assert
        var seen = JsonNode.Parse(answer.Text);

        Assert.Equal("MCP API Key User", seen["caller"].GetValue<string>());
        Assert.Contains(McpSiteFixture.KeyRole, seen["claims"].AsArray().Select(claim => claim.GetValue<string>()));
        Assert.Equal("fr-FR", seen["culture"].GetValue<string>());
        Assert.Equal(tenant, seen["tenant"].GetValue<string>());
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant)]
    [InlineData(McpSiteFixture.StatelessTenant)]
    public async Task APermissionTakenAwayDuringASession_IsGoneFromTheNextCall(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var before = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "may: before" });
        var earlier = await _site.GetAuditEventsAsync(tenant);

        // Act
        await _site.SetKeyRolePermissionsAsync(tenant, "ManageInventory");

        McpToolAnswer after;

        try
        {
            after = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "may: after" });
        }
        finally
        {
            await _site.SetKeyRolePermissionsAsync(tenant, "ManageCustomers", "ManageInventory");
        }

        // Assert
        Assert.False(before.IsError, before.Text);
        Assert.True(after.IsError, after.Text);
        Assert.Equal("may: before", Assert.Single(await _site.GetNotesAsync(tenant, "may:")).Text);
        Assert.Equal(["AIToolCallRefused not_offered"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant)]
    [InlineData(McpSiteFixture.StatelessTenant)]
    public async Task AKeyReplacedDuringASession_IsRefusedFromTheNextCall(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var before = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "key: before" });

        // Act
        await _site.ReplaceKeyAsync(tenant, "another-mcp-site-test-key-0123456789-abcdefghij");

        InvalidOperationException refusal;

        try
        {
            refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => client.CallToolAsync("saveNote", new JsonObject { ["text"] = "key: after" }));
        }
        finally
        {
            await _site.ReplaceKeyAsync(tenant, McpSiteFixture.ApiKey);
        }

        // Assert
        Assert.False(before.IsError, before.Text);
        Assert.StartsWith("tools/call answered 401", refusal.Message);
        Assert.Equal("key: before", Assert.Single(await _site.GetNotesAsync(tenant, "key:")).Text);
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant)]
    [InlineData(McpSiteFixture.StatelessTenant)]
    public async Task ASignedInUsersWork_IsStoredAsTheirs(string tenant)
    {
        // Arrange
        var token = await _site.GetUserTokenAsync(tenant);
        await _site.SetAuthenticationAsync(tenant, "OpenId");

        McpToolAnswer answer;

        try
        {
            using var client = await _site.ConnectAsync(tenant, token);

            // Act
            answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "signed in" });
        }
        finally
        {
            await _site.SetAuthenticationAsync(tenant, "ApiKey");
        }

        // Assert
        Assert.False(answer.IsError, answer.Text);
        Assert.Equal(TestSiteLogin.UserName, Assert.Single(await _site.GetNotesAsync(tenant, "signed in")).SavedBy);
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant)]
    [InlineData(McpSiteFixture.StatelessTenant)]
    public async Task AClientThatSignsInAsNoOne_IsAVisitor(string tenant)
    {
        // Arrange
        await _site.SetAuthenticationAsync(tenant, "None");

        McpToolAnswer answer;

        try
        {
            using var client = await _site.ConnectAsync(tenant, apiKey: null);

            // Act
            answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "visitor" });
        }
        finally
        {
            await _site.SetAuthenticationAsync(tenant, "ApiKey");
        }

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Empty(await _site.GetNotesAsync(tenant, "visitor"));
    }

    [Fact]
    public async Task ACallWithoutASession_IsCanceledWhenItsClientLeaves_AndItsWorkIsUndone()
    {
        // Arrange
        using var client = await _site.ConnectAsync(McpSiteFixture.StatelessTenant);
        using var connection = new CancellationTokenSource();
        var call = client.CallToolAsync("saveNote", new JsonObject { ["text"] = "left without a session", ["then"] = "wait to be canceled" }, connection);
        await _site.Signals.WaitForAsync("left without a session: started");

        // Act
        await connection.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

        // Assert
        await _site.Signals.WaitForAsync("left without a session: ended");
        Assert.Empty(await _site.GetNotesAsync(McpSiteFixture.StatelessTenant, "left without a session"));
    }

    [Fact]
    public async Task ACallWhoseClientLeft_GoesOnAsItsCaller()
    {
        // Arrange
        using var client = await _site.ConnectAsync(McpSiteFixture.SessionTenant);
        using var connection = new CancellationTokenSource();
        var call = client.CallToolAsync("saveNote", new JsonObject { ["text"] = "client left", ["then"] = "wait for the client to leave" }, connection);
        await _site.Signals.WaitForAsync("client left: started");

        // Act
        await connection.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

        // Assert
        await _site.Signals.WaitForAsync("client left: ended");
        Assert.Equal("MCP API Key User", Assert.Single(await _site.GetNotesAsync(McpSiteFixture.SessionTenant, "client left")).SavedBy);

        // The jobs the work starts after the HTTP request are not lost with the connection either.
        await _site.Signals.WaitForAsync("client left: job ran");
    }
}
