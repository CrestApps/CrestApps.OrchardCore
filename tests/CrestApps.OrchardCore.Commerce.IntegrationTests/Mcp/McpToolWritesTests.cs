using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// What a tool, a prompt or a resource writes when an MCP client asks for it, in the default session mode and without
/// sessions: it is stored before the client is told so, it is undone when the request fails, and a tool call is recorded
/// either way.
/// </summary>
[Collection(McpSiteCollection.Name)]
public sealed class McpToolWritesTests
{
    private readonly McpSiteFixture _site;

    public McpToolWritesTests(McpSiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Tenants => [McpSiteFixture.SessionTenant, McpSiteFixture.StatelessTenant];

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task AToolsRecord_IsStored(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);

        Assert.Equal(tenant == McpSiteFixture.SessionTenant, client.Id is not null);

        // Act
        var customer = await client.CallToolAsync("saveCustomer", new JsonObject { ["firstName"] = "Nora", ["lastName"] = $"Lindqvist {tenant}" });
        var location = await client.CallToolAsync("saveStockLocation", new JsonObject { ["name"] = $"Harbour {tenant}" });

        // Assert
        Assert.False(customer.IsError, customer.Text);
        Assert.False(location.IsError, location.Text);

        await _site.Host.InTenantAsync(tenant, async services =>
        {
            var customers = await services.GetRequiredService<ICustomerStore>().PageAsync(new CustomerQuery { Search = "Nora" }, 0, 10);
            var locations = await services.GetRequiredService<IInventoryLocationService>().GetLocationsAsync();

            Assert.Equal($"Lindqvist {tenant}", Assert.Single(customers.Customers).LastName);
            Assert.Single(locations, entry => entry.Name == $"Harbour {tenant}");
        });
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, "throw")]
    [InlineData(McpSiteFixture.SessionTenant, "report a failure")]
    [InlineData(McpSiteFixture.StatelessTenant, "throw")]
    [InlineData(McpSiteFixture.StatelessTenant, "report a failure")]
    public async Task AFailedToolsWork_IsUndone_AndTheCallIsRecordedOnce(string tenant, string then)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = $"failed: {then}", ["then"] = then });

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Empty(await _site.GetNotesAsync(tenant, $"failed: {then}"));
        Assert.StartsWith("AIToolCallFailed", Assert.Single((await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count)));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task AReadOfTheHttpRequestItself_DoesNotKeepADatabaseConnectionFromTheTool(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        client.ReadsOnArrival = true;

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "connection", ["then"] = "look at the connection of the HTTP request" });

        // Assert
        Assert.False(answer.IsError, answer.Text);
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task AWriteOfTheHttpRequestItself_DoesNotBlockTheTool(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        client.WritesOnArrival = "arrival: request";

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "arrival: tool" });

        // Assert
        Assert.False(answer.IsError, answer.Text);
        Assert.Equal(["arrival: request", "arrival: tool"], (await _site.GetNotesAsync(tenant, "arrival:")).Select(note => note.Text).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task AWriteOfTheHttpRequestItself_StaysWhenTheToolFails(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        client.WritesOnArrival = "kept: request";

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "kept: tool", ["then"] = "throw" });

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Equal("kept: request", Assert.Single(await _site.GetNotesAsync(tenant, "kept:")).Text);
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task AWriteOfTheHttpRequestThatCannotBeStored_IsAnsweredWithAnError(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        client.WritesOnArrival = "refused: request";
        client.FailsToCommitOnArrival = true;

        // Act
        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => client
            .CallToolAsync("saveNote", new JsonObject { ["text"] = "refused: tool" })
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        client.WritesOnArrival = null;
        var next = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "refused: next" });

        // Assert
        Assert.StartsWith("tools/call answered 500", refusal.Message);
        Assert.False(next.IsError, next.Text);
        Assert.Equal("refused: next", Assert.Single(await _site.GetNotesAsync(tenant, "refused:")).Text);
    }

    [Fact]
    public async Task AWriteOfARequestThatOpensAStream_DoesNotBlockTheTools()
    {
        // Arrange
        using var client = await _site.ConnectAsync(McpSiteFixture.SessionTenant);
        client.WritesOnArrival = "stream: request";
        using var stream = await client.OpenStreamAsync();
        client.WritesOnArrival = null;

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "stream: tool" });

        // Assert
        Assert.False(answer.IsError, answer.Text);
        Assert.Equal(["stream: request", "stream: tool"], (await _site.GetNotesAsync(McpSiteFixture.SessionTenant, "stream:")).Select(note => note.Text).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithoutTheAuditTrail_WorkIsStoredAndUndoneToo()
    {
        // Arrange
        using var client = await _site.ConnectAsync(McpSiteFixture.UnauditedTenant);

        // Act
        var done = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "unaudited" });
        var failed = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "unaudited too", ["then"] = "throw" });

        // Assert
        Assert.False(done.IsError, done.Text);
        Assert.True(failed.IsError, failed.Text);
        Assert.Equal(["unaudited"], (await _site.GetNotesAsync(McpSiteFixture.UnauditedTenant, "unaudited")).Select(note => note.Text));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task ACall_IsRecordedOnce(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);

        // Act
        await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "recorded" });

        // Assert
        Assert.Equal(["AIToolCalled"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task AToolThatCancelsItsSession_AnswersForItself_AndIsRecorded(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "session canceled", ["then"] = "cancel the session" });

        // Assert
        Assert.False(answer.IsError, answer.Text);
        Assert.Contains("could not be saved", answer.Text, StringComparison.Ordinal);
        Assert.Empty(await _site.GetNotesAsync(tenant, "session canceled"));
        Assert.Equal(["AIToolCalled"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task ACallThatTurnsTheAuditTrailOff_IsStillRecorded(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);

        McpToolAnswer answer;

        try
        {
            // Act
            answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "audit off", ["then"] = "turn the Audit Trail off" });
        }
        finally
        {
            await _site.TurnTheAuditTrailOnAsync(tenant);
        }

        // Assert
        Assert.False(answer.IsError, answer.Text);
        Assert.Equal(["AIToolCalled"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task WorkThatCannotBeStored_IsAnsweredWithAnError_AndRecordedSo(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "not stored", ["then"] = "fail to commit" });

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Empty(await _site.GetNotesAsync(tenant, "not stored"));
        Assert.Equal(["AIToolCalled request_failed"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, "commit", false)]
    [InlineData(McpSiteFixture.SessionTenant, "commit and throw", true)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit", false)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit and throw", true)]
    public async Task AToolThatCommitsItself_StoresItsRecordOnce(string tenant, string then, bool isError)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = $"own {then}.", ["then"] = then });

        // Assert
        Assert.Equal(isError, answer.IsError);
        Assert.Single(await _site.GetNotesAsync(tenant, $"own {then}."));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task ADocumentAToolCommittedBeforeItFailed_IsTheOneTheSiteUses(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var name = $"Renamed in {tenant}";

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = name, ["then"] = "rename the site, commit and throw" });

        // Assert
        Assert.True(answer.IsError, answer.Text);

        var (stored, used) = await _site.Host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();

            return ((await siteService.LoadSiteSettingsAsync()).SiteName, (await siteService.GetSiteSettingsAsync()).SiteName);
        });

        Assert.Equal(name, stored);
        Assert.Equal(name, used);
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, "save in a child scope", new[] { "child", "child, child scope" })]
    [InlineData(McpSiteFixture.SessionTenant, "save in a child scope and throw", new[] { "child, child scope" })]
    [InlineData(McpSiteFixture.StatelessTenant, "save in a child scope", new[] { "child", "child, child scope" })]
    [InlineData(McpSiteFixture.StatelessTenant, "save in a child scope and throw", new[] { "child, child scope" })]
    public async Task WhatAToolSavesInAChildScope_IsStoredOnce_AndStaysWhenTheToolFails(string tenant, string then, string[] stored)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var text = $"{then.Length} child";

        // Act
        await client.CallToolAsync("saveNote", new JsonObject { ["text"] = text, ["then"] = then });

        // Assert
        Assert.Equal(stored.Select(note => $"{then.Length} {note}"), (await _site.GetNotesAsync(tenant, text)).Select(note => note.Text).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, false)]
    [InlineData(McpSiteFixture.SessionTenant, true)]
    [InlineData(McpSiteFixture.StatelessTenant, true)]
    public async Task AClientThatCancelsOrLeavesDuringTheCommit_DoesNotStopIt(string tenant, bool leaves)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        using var connection = new CancellationTokenSource();
        var text = $"commit of {tenant} goes on {leaves}";
        var call = client.CallToolAsync("saveNote", new JsonObject { ["text"] = text, ["then"] = "wait in the commit" }, connection);
        await _site.Signals.WaitForAsync($"{text}: committing");

        // Act
        if (leaves)
        {
            await connection.CancelAsync();
        }
        else
        {
            await client.CancelLastRequestAsync();
        }

        _site.Signals.Set($"{text}: go on");

        // Assert
        await _site.Signals.WaitForAsync($"{text}: ended");
        Assert.Single(await _site.GetNotesAsync(tenant, text));

        // A canceled call gets no answer, so its client closes the connection too.
        await connection.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task DeferredWork_FindsTheToolsRecord_AndDoesNotHoldTheAnswerUp(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        client.Answered = () => _site.Signals.Set($"deferred {tenant}: answered");

        // Act
        await client.CallToolAsync("saveNote", new JsonObject { ["text"] = $"deferred {tenant}", ["then"] = "defer" });

        // Assert
        var found = Assert.Single(await _site.GetNotesAsync(tenant, $"deferred {tenant}, found"));

        Assert.Equal($"deferred {tenant}, found 1 time", found.Text);
        Assert.Equal("MCP API Key User", found.SavedBy);
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task AFailedToolThatStoredNothing_LeavesNothingBehind(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        client.Answered = () => _site.Signals.Set($"nothing {tenant}: answered");

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = $"nothing {tenant}", ["then"] = "defer and throw" });

        // Assert: the response has ended, and with it all work of the call.
        Assert.True(answer.IsError, answer.Text);
        Assert.Empty(await _site.GetNotesAsync(tenant, $"nothing {tenant}"));
        Assert.False(_site.Signals.IsSet($"nothing {tenant}: committed"));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task AFailedToolThatCommittedAPart_KeepsThatPart_AndWhatFollowsFromIt(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        client.Answered = () => _site.Signals.Set($"a part {tenant}: answered");

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = $"a part {tenant}", ["then"] = "defer, commit, save more and throw" });

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Equal(
            [$"a part {tenant}", $"a part {tenant}, found 1 time"],
            (await _site.GetNotesAsync(tenant, $"a part {tenant}")).Select(note => note.Text).Order(StringComparer.Ordinal));
        Assert.True(_site.Signals.IsSet($"a part {tenant}: committed"));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task WhatTheCommitSetsOff_FailsTheCallToo(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "commit sets off", ["then"] = "fail after the commit" });

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Equal(["AIToolCalled request_failed"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task ATenantReleasedByATool_IsShutDown_OnceTheCallIsDone(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        client.Answered = () => _site.Signals.Set($"release {tenant}: answered");

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = $"release {tenant}", ["then"] = "release the tenant" });

        // Assert
        Assert.False(answer.IsError, answer.Text);
        await _site.Signals.WaitForAsync($"release {tenant}: terminated");
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task DeferredWorkThatFails_DoesNotMakeAStoredCallAFailedOne(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "deferred failure", ["then"] = "defer a failure" });

        // Assert
        Assert.False(answer.IsError, answer.Text);
        Assert.Single(await _site.GetNotesAsync(tenant, "deferred failure"));
        Assert.Equal(["AIToolCalled"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task AToolCalledByAFailedTool_IsUndoneToo_AndRecordedSo(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = "nested", ["then"] = "call another tool and throw" });

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Empty(await _site.GetNotesAsync(tenant, "nested"));

        var recorded = (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count).ToList();

        Assert.Equal(2, recorded.Count);
        Assert.Equal("AIToolCalled request_failed", recorded[0]);
        Assert.StartsWith("AIToolCallFailed", recorded[1]);
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task ATenantThatFailsToShutDownBeforeTheCommit_MakesTheCallAFailedOne(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);

        // The tenant is reloaded between the arrival of the HTTP request and the call, so the scope of the call is the only
        // one of the tenant's new context, and shuts it down when the tool releases that too.
        client.WaitsOnArrival = $"shut down {tenant}";
        var call = client.CallToolAsync("saveNote", new JsonObject { ["text"] = "shut down", ["then"] = "release a tenant that can't stop" });
        await _site.Signals.WaitForAsync($"shut down {tenant}: arrived");
        await _site.ReloadAsync(tenant);

        // Act
        _site.Signals.Set($"shut down {tenant}: go on");
        var answer = await call;

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Empty(await _site.GetNotesAsync(tenant, "shut down"));
        Assert.Equal(["AIToolCalled request_failed"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task ACommitThatFailsInTheLastScopeOfATenant_IsStillAnswered(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var earlier = await _site.GetAuditEventsAsync(tenant);
        client.WaitsOnArrival = $"last scope {tenant}";
        var call = client.CallToolAsync("saveNote", new JsonObject { ["text"] = "last scope", ["then"] = "rename the site, release the tenant and fail to commit" });
        await _site.Signals.WaitForAsync($"last scope {tenant}: arrived");
        await _site.ReloadAsync(tenant);

        // Act
        _site.Signals.Set($"last scope {tenant}: go on");
        var answer = await call.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Empty(await _site.GetNotesAsync(tenant, "last scope"));
        Assert.Equal(["AIToolCalled request_failed"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task PromptAndResourceRequests_StoreWhatTheyWrite_UnlessTheyFail(string tenant)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);

        // Act
        await client.RequestAsync("prompts/list", []);
        await client.RequestAsync("prompts/get", new JsonObject { ["name"] = "any" });
        await client.RequestAsync("resources/list", []);
        await client.RequestAsync("resources/templates/list", []);
        await client.RequestAsync("resources/read", new JsonObject { ["uri"] = "test://found" });
        var missing = await client.RequestAsync("resources/read", new JsonObject { ["uri"] = "test://missing" });

        // Assert
        Assert.NotNull(missing["error"]);

        var notes = (await _site.GetNotesAsync(tenant, "prompts/")).Concat(await _site.GetNotesAsync(tenant, "resources/"));

        Assert.Equal(
            ["prompts/get", "prompts/list", "resources/list", "resources/read test://found", "resources/templates/list"],
            notes.Select(note => note.Text).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task ToolsLeftOutOfTheList_AreRecorded(string tenant)
    {
        // Arrange
        await _site.SetKeyRolePermissionsAsync(tenant, "ManageInventory");
        var earlier = await _site.GetAuditEventsAsync(tenant);

        try
        {
            using var client = await _site.ConnectAsync(tenant);

            // Act
            await client.RequestAsync("tools/list", []);
        }
        finally
        {
            await _site.SetKeyRolePermissionsAsync(tenant, "ManageCustomers", "ManageInventory");
        }

        // Assert
        Assert.Equal(["AIToolsNotOffered"], (await _site.GetAuditEventsAsync(tenant)).Skip(earlier.Count));
    }

    [Fact]
    public async Task CallsAtOnceInOneSession_AreAllStored()
    {
        // Arrange
        using var client = await _site.ConnectAsync(McpSiteFixture.SessionTenant);

        // Act
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(number =>
            client.CallToolAsync("saveNote", new JsonObject { ["text"] = $"at once {number}", ["then"] = number % 4 == 3 ? "throw" : null })));

        // Assert
        Assert.Equal(2, answers.Count(answer => answer.IsError));

        var notes = await _site.GetNotesAsync(McpSiteFixture.SessionTenant, "at once");

        Assert.Equal(["at once 0", "at once 1", "at once 2", "at once 4", "at once 5", "at once 6"], notes.Select(note => note.Text).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ACanceledCallsWork_IsUndone()
    {
        // Arrange
        using var client = await _site.ConnectAsync(McpSiteFixture.SessionTenant);
        using var connection = new CancellationTokenSource();
        var call = client.CallToolAsync("saveNote", new JsonObject { ["text"] = "canceled", ["then"] = "wait to be canceled" }, connection);
        await _site.Signals.WaitForAsync("canceled: started");

        // Act
        await client.CancelLastRequestAsync();

        // Assert
        await _site.Signals.WaitForAsync("canceled: ended");
        Assert.Empty(await _site.GetNotesAsync(McpSiteFixture.SessionTenant, "canceled"));

        await connection.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
    }
}
