using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.AI;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using TimelineAIToolsStartup = CrestApps.OrchardCore.Timeline.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Timeline.AI;

/// <summary>
/// <c>redactTimelineEntry</c> redacts as the timeline card's Redact button does: only for a signed-in person with Redact
/// timeline entries who may read the entry, through the timeline service, which empties the text and marks who redacted
/// it and when; the Attachments feature's entry handler deletes the entry's files with it. It asks for approval: a
/// redaction can't be undone.
/// </summary>
public sealed class RedactTimelineEntryToolTests
{
    private static readonly RecordRef _acme = new("Content", "acme");

    [Fact]
    public async Task ACallerWhoIsNotSignedIn_OrWithoutThePermission_IsRefused_AndNothingIsRedacted()
    {
        // Arrange
        var anonymous = Kit(grant: true);
        var noPermission = Kit(grant: false);

        anonymous.User = TimelineAIToolTestKit.Anonymous();

        // Act
        var notSignedIn = await anonymous.InvokeAsync(new RedactTimelineEntryTool(), new() { ["entryId"] = "n1" });
        var refused = await noPermission.InvokeAsync(new RedactTimelineEntryTool(), new() { ["entryId"] = "n1" });

        // Assert
        Assert.Equal(TimelineAIToolBase.SignInRequired, notSignedIn);
        Assert.Equal(RedactTimelineEntryTool.NotAllowed, refused);
        Assert.Equal("Card number 4111", Entry(noPermission).Body);
        Assert.Empty(((RedactingTimeline)noPermission.TimelineService).Redactions);
    }

    [Fact]
    public async Task AnEntryTheUserMayNotRead_IsAnsweredAsOneThatDoesNotExist()
    {
        // Arrange
        var kit = Kit(grant: true);
        kit.Access.View = (_, _) => false;

        // Act
        var hidden = await kit.InvokeAsync(new RedactTimelineEntryTool(), new() { ["entryId"] = "n1" });
        var missing = await kit.InvokeAsync(new RedactTimelineEntryTool(), new() { ["entryId"] = "nope" });

        // Assert
        Assert.Equal(RedactTimelineEntryTool.NotFound, hidden);
        Assert.Equal(RedactTimelineEntryTool.NotFound, missing);
        Assert.Equal("Card number 4111", Entry(kit).Body);
    }

    [Fact]
    public async Task AnEntry_IsRedactedUnderTheUsersName_AndCommitted_KeepingTheEntry()
    {
        // Arrange
        var kit = Kit(grant: true);

        // Act
        var result = TimelineJson(await kit.InvokeAsync(new RedactTimelineEntryTool(), new() { ["entryId"] = "n1" }));
        var entry = Entry(kit);

        // Assert
        Assert.True(result.GetProperty("redacted").GetBoolean());
        Assert.Equal("n1", result.GetProperty("entryId").GetString());
        Assert.Equal("Acme Corp", result.GetProperty("record").GetProperty("title").GetString());
        Assert.Equal(2, result.GetProperty("filesRemoved").GetInt32());
        Assert.Equal("The entry's text and its 2 file(s) were removed. The entry stays on the timeline, marked as redacted by the user.", result.GetProperty("message").GetString());
        Assert.Null(entry.Body);
        Assert.Equal(TimelineAIToolTestKit.Ana, entry.RedactedBy);
        Assert.Equal(TimelineAIToolTestKit.Ana, Assert.Single(((RedactingTimeline)kit.TimelineService).Redactions));
        kit.Session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AnEntryAlreadyRedacted_IsNotRedactedAgain()
    {
        // Arrange
        var kit = Kit(grant: true);
        Entry(kit).RedactedUtc = TimelineAIToolTestKit.Now;

        // Act
        var result = TimelineJson(await kit.InvokeAsync(new RedactTimelineEntryTool(), new() { ["entryId"] = "n1" }));

        // Assert
        Assert.False(result.GetProperty("redacted").GetBoolean());
        Assert.Equal("Nothing was redacted: the entry was already redacted.", result.GetProperty("message").GetString());
        Assert.Empty(((RedactingTimeline)kit.TimelineService).Redactions);
    }

    [Fact]
    public async Task TheFilesCleanup_DeletesARedactedEntrysFiles()
    {
        // Arrange
        var attachments = new Mock<IAttachmentService>();
        ITimelineEntryHandler handler = new TimelineEntryFilesCleanup(attachments.Object);

        // Act
        await handler.RedactedAsync(new TimelineEntry { ItemId = "n1", AttachmentIds = ["f1", "f2"] }, TestContext.Current.CancellationToken);

        // Assert
        attachments.Verify(service => service.DeleteAsync("f1", It.IsAny<CancellationToken>()), Times.Once);
        attachments.Verify(service => service.DeleteAsync("f2", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void IsRegisteredWithItsTexts_AndAsksForApproval()
    {
        // Act
        var tools = TimelineToolRegistrations();
        var tool = tools[RedactTimelineEntryTool.TheName];

        // Assert
        Assert.Equal(RedactTimelineEntryTool.TheName, new RedactTimelineEntryTool().Name);
        Assert.Equal("Redact Timeline Entry", tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Timeline", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.True(tool.RequiresApproval);
        Assert.Equal(3, tools.Count);
    }

    private static TimelineAIToolTestKit Kit(bool grant)
    {
        var timeline = new RedactingTimeline();

        timeline.Inner.Entries.Add(new TimelineEntry
        {
            ItemId = "n1",
            Subject = _acme,
            Kind = TimelineConstants.Kinds.Note,
            Visibility = TimelineVisibility.Internal,
            Body = "Card number 4111",
            AttachmentIds = ["f1", "f2"],
            CreatedUtc = TimelineAIToolTestKit.Now.AddHours(-1),
        });

        return new TimelineAIToolTestKit
        {
            TimelineService = timeline,
            Grants = grant ? [TimelinePermissions.RedactTimelineEntries] : [],
        };
    }

    private static TimelineEntry Entry(TimelineAIToolTestKit kit)
        => ((RedactingTimeline)kit.TimelineService).Inner.Entries.Single(entry => entry.ItemId == "n1");

    private static System.Text.Json.JsonElement TimelineJson(string result)
        => CrestApps.OrchardCore.Tests.Agent.AgentToolTestContext.ReadJson(result);

    private static IReadOnlyDictionary<string, AIToolDefinitionEntry> TimelineToolRegistrations()
    {
        var services = new ServiceCollection();

        new TimelineAIToolsStartup(new CrestApps.OrchardCore.Tests.Modules.Reports.Designer.PassThroughStringLocalizer<TimelineAIToolsStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
    }

    // The in-memory timeline, which redacts as the real service does: the text goes, and who redacted it and when stay.
    private sealed class RedactingTimeline : ITimelineService
    {
        public InMemoryTimelineService Inner { get; } = new();

        public List<PartyRef> Redactions { get; } = [];

        public Task<TimelineResult> AddAsync(TimelineEntry entry, CancellationToken cancellationToken = default)
            => Inner.AddAsync(entry, cancellationToken);

        public Task<TimelineResult> ImportAsync(TimelineEntry entry, CancellationToken cancellationToken = default)
            => Inner.ImportAsync(entry, cancellationToken);

        public Task<TimelineResult> UpdateAsync(string entryId, Action<TimelineEntryChanges> change, CancellationToken cancellationToken = default)
            => Inner.UpdateAsync(entryId, change, cancellationToken);

        public Task<TimelineEntry> FindAsync(string entryId, CancellationToken cancellationToken = default)
            => Inner.FindAsync(entryId, cancellationToken);

        public Task<TimelineEntry> FindByExternalIdAsync(string externalId, CancellationToken cancellationToken = default)
            => Inner.FindByExternalIdAsync(externalId, cancellationToken);

        public Task<TimelinePage> ListAsync(TimelineQuery query, CancellationToken cancellationToken = default)
            => Inner.ListAsync(query, cancellationToken);

        public Task<TimelineResult> RedactAsync(string entryId, PartyRef by, CancellationToken cancellationToken = default)
        {
            var entry = Inner.Entries.Single(candidate => candidate.ItemId == entryId);

            entry.Body = null;
            entry.RedactedUtc = TimelineAIToolTestKit.Now;
            entry.RedactedBy = by;
            Redactions.Add(by);

            return Task.FromResult(new TimelineResult { Entry = entry });
        }

        public Task<int> DeleteAllAsync(RecordRef subject, CancellationToken cancellationToken = default)
            => Inner.DeleteAllAsync(subject, cancellationToken);

        public Task<int> ScrubAsync(RecordRef subject, Func<string, string> scrub, CancellationToken cancellationToken = default)
            => Inner.ScrubAsync(subject, scrub, cancellationToken);
    }
}
