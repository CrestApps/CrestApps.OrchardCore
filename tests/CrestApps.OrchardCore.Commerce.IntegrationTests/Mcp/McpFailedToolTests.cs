using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Autoroute.Services;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Lists.Models;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// What becomes of the work a failed tool left for later, such as detaching the children of an account it deleted or
/// refreshing the routes of a page it published: it follows what is stored, and nothing else.
/// </summary>
[Collection(McpSiteCollection.Name)]
public sealed class McpFailedToolTests
{
    private readonly McpSiteFixture _site;

    public McpFailedToolTests(McpSiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, null, false, false)]
    [InlineData(McpSiteFixture.SessionTenant, null, true, true)]
    [InlineData(McpSiteFixture.SessionTenant, "before", true, true)]
    [InlineData(McpSiteFixture.SessionTenant, "after", true, false)]
    [InlineData(McpSiteFixture.StatelessTenant, null, false, false)]
    [InlineData(McpSiteFixture.StatelessTenant, null, true, true)]
    [InlineData(McpSiteFixture.StatelessTenant, "before", true, true)]
    [InlineData(McpSiteFixture.StatelessTenant, "after", true, false)]
    public async Task TheChildrenOfADeletedAccount_AreDetached_OnlyWhenItsDeletionIsStored(string tenant, string commit, bool fails, bool staysAttached)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var (accountId, childId) = await _site.Host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync("Account");
            account.DisplayText = "Harbour Ltd";
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var child = await contentManager.NewAsync(ChangeContentTool.PageType);
            child.DisplayText = "A record of the account";
            child.Weld(new ContainedPart { ListContentItemId = account.ContentItemId, ListContentType = account.ContentType });
            await contentManager.CreateAsync(child, VersionOptions.Published);

            return (account.ContentItemId, child.ContentItemId);
        });

        // Act
        var answer = await client.CallToolAsync(ChangeContentTool.TheName, new JsonObject { ["delete"] = accountId, ["commit"] = commit, ["fails"] = fails });

        // Assert: the response has ended, and with it the work the tool left for later.
        Assert.Equal(fails, answer.IsError);

        var (account, child) = await _site.Host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();

            return (await contentManager.GetAsync(accountId, VersionOptions.Latest), await contentManager.GetAsync(childId, VersionOptions.Latest));
        });

        Assert.Equal(staysAttached, account is not null);
        Assert.Equal(staysAttached, child.Has<ContainedPart>());
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, null, false, true)]
    [InlineData(McpSiteFixture.SessionTenant, null, true, false)]
    [InlineData(McpSiteFixture.SessionTenant, "after", true, true)]
    [InlineData(McpSiteFixture.StatelessTenant, null, false, true)]
    [InlineData(McpSiteFixture.StatelessTenant, null, true, false)]
    [InlineData(McpSiteFixture.StatelessTenant, "after", true, true)]
    public async Task APublishedPage_HasItsRoute_WhenItIsStored(string tenant, string commit, bool fails, bool isStored)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var path = $"page-{commit}-{fails}".ToLowerInvariant();

        // The site has read its routes before, so a page that is stored later is found only when they are refreshed.
        Assert.False(await HasRouteAsync(tenant, path));

        // Act
        var answer = await client.CallToolAsync(ChangeContentTool.TheName, new JsonObject { ["publish"] = path, ["commit"] = commit, ["fails"] = fails });

        // Assert
        Assert.Equal(fails, answer.IsError);
        Assert.Equal(isStored, await HasRouteAsync(tenant, path));
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, "save nothing, defer and throw", 0)]
    [InlineData(McpSiteFixture.SessionTenant, "defer and fail its own commit", 0)]
    [InlineData(McpSiteFixture.SessionTenant, "defer, commit in a service scope and throw", 0)]
    [InlineData(McpSiteFixture.SessionTenant, "defer, cancel, save again and throw", 0)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, save more, defer and throw", 0)]
    [InlineData(McpSiteFixture.SessionTenant, "defer a conflict, save and catch it, and throw", 0)]
    [InlineData(McpSiteFixture.SessionTenant, "defer a conflict, read and catch it, save again and throw", 0)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, read with a transaction, defer and throw", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, defer and fail to commit more", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, defer and throw", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, defer, save more and throw", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "defer, commit, save more and throw", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "save nothing, defer and throw", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "defer and fail its own commit", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "defer, commit in a service scope and throw", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "defer, cancel, save again and throw", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, save more, defer and throw", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "defer a conflict, save and catch it, and throw", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "defer a conflict, read and catch it, save again and throw", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, read with a transaction, defer and throw", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, defer and fail to commit more", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, defer and throw", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, defer, save more and throw", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "defer, commit, save more and throw", 1)]
    public async Task DeferredWork_OfAFailedTool_Runs_WhenItIsAboutWhatTheToolCommitted(string tenant, string then, int runs)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var text = $"{tenant}: {then}";
        client.Answered = () => _site.Signals.Set($"{text}: answered");

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = text, ["then"] = then });

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Equal(runs, (await _site.GetNotesAsync(tenant, $"{text}, found")).Count);
        Assert.Empty(await _site.GetNotesAsync(tenant, $"{text}, not committed"));
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, "defer a notice and throw")]
    [InlineData(McpSiteFixture.SessionTenant, "defer a notice and fail to commit")]
    [InlineData(McpSiteFixture.SessionTenant, "commit, save more, defer a notice and throw")]
    [InlineData(McpSiteFixture.StatelessTenant, "defer a notice and throw")]
    [InlineData(McpSiteFixture.StatelessTenant, "defer a notice and fail to commit")]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, save more, defer a notice and throw")]
    public async Task ANoticeAboutTheFailure_IsSentOnce_AlsoWhenEverythingElseIsUndone(string tenant, string then)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var text = $"{tenant}: {then}";
        client.Answered = () => _site.Signals.Set($"{text}: answered");

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = text, ["then"] = then });

        // Assert
        Assert.True(answer.IsError, answer.Text);
        Assert.Single(await _site.GetNotesAsync(tenant, $"{text}, notice"));
        Assert.Empty(await _site.GetNotesAsync(tenant, $"{text}, found"));
        Assert.Empty(await _site.GetNotesAsync(tenant, $"{text}, not committed"));
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, "commit, defer, save more and throw", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, defer and fail to commit more", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "commit", 0)]
    [InlineData(McpSiteFixture.SessionTenant, "throw", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, defer, save more and throw", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, defer and fail to commit more", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "throw", 0)]
    public async Task ACallThatFailsAfterACommit_IsLoggedOnce_WithoutWhatItWasGiven(string tenant, string then, int warnings)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var text = $"logged {tenant}: {then}";
        client.Answered = () => _site.Signals.Set($"{text}: answered");
        var earlier = _site.Log.Warnings.Count;

        // Act
        await client.CallToolAsync("saveNote", new JsonObject { ["text"] = text, ["then"] = then });

        // Assert
        var logged = _site.Log.Warnings.Skip(earlier).ToArray();

        Assert.Equal(warnings, logged.Length);
        Assert.All(logged, warning =>
        {
            Assert.Contains("'saveNote' failed after it had stored changes", warning, StringComparison.Ordinal);
            Assert.DoesNotContain(text, warning, StringComparison.Ordinal);
            Assert.DoesNotContain("Exception", warning, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(McpSiteFixture.SessionTenant, "commit and record an event", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, record an event and commit it", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, record an event, save more and throw", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, read with a transaction, record an event and throw", 1)]
    [InlineData(McpSiteFixture.SessionTenant, "commit, save more, record an event and throw", 0)]
    [InlineData(McpSiteFixture.SessionTenant, "record an event and throw", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit and record an event", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, record an event and commit it", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, record an event, save more and throw", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, read with a transaction, record an event and throw", 1)]
    [InlineData(McpSiteFixture.StatelessTenant, "commit, save more, record an event and throw", 0)]
    [InlineData(McpSiteFixture.StatelessTenant, "record an event and throw", 0)]
    public async Task AnAuditTrailEventOfATool_IsStoredOnce_WithTheCommitItFollows(string tenant, string then, int events)
    {
        // Arrange
        using var client = await _site.ConnectAsync(tenant);
        var text = $"{tenant}: {then}";

        // Act
        var answer = await client.CallToolAsync("saveNote", new JsonObject { ["text"] = text, ["then"] = then });

        // Assert
        Assert.Equal(then.EndsWith("throw", StringComparison.Ordinal), answer.IsError);
        Assert.Equal(events, await _site.CountNoteEventsAsync(tenant, text));
        Assert.Empty(await _site.GetNotesAsync(tenant, $"{text}, not committed"));
    }

    private Task<bool> HasRouteAsync(string tenant, string path)
        => _site.Host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IAutorouteEntries>().TryGetEntryByPathAsync($"/{path}")).Item1);
}
