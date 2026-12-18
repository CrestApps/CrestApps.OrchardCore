using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.AI;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Timeline.AI;

/// <summary>
/// The timeline tools ask the module of the record, as the timeline card does: who reads its internal entries may read the
/// timeline, and who may add notes may add one.
/// </summary>
public sealed class TimelineToolAccessTests
{
    private readonly FakeTimelineAccess _access = new();

    private readonly Mock<IRecordDirectory> _directory = new();

    [Fact]
    public async Task ReadingATimeline_NeedsTheRightToItsInternalEntries()
    {
        // Arrange: a contact has no public entries, so the right to those says nothing about it.
        _access.View = (record, visibility) => record == new RecordRef("Content", "acme") && visibility == TimelineVisibility.Internal;

        // Act
        var allowed = await DecideAsync(GetTimelineTool.TheName, "acme");
        var other = await DecideAsync(GetTimelineTool.TheName, "globex");

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(other.IsAllowed);
    }

    [Fact]
    public async Task SomebodyWhoReadsOnlyThePublicEntries_IsRefused()
    {
        // Arrange
        _access.View = (_, visibility) => visibility == TimelineVisibility.Public;

        // Act & Assert
        Assert.False((await DecideAsync(GetTimelineTool.TheName, "acme")).IsAllowed);
    }

    [Fact]
    public async Task AddingANote_NeedsTheRightToAddInternalNotes()
    {
        // Arrange
        _access.View = (_, _) => false;
        _access.Add = (record, kind, visibility) => record.Id == "acme" && kind == TimelineConstants.Kinds.Note && visibility == TimelineVisibility.Internal;

        // Act
        var allowed = await DecideAsync(AddTimelineNoteTool.TheName, "acme");
        var other = await DecideAsync(AddTimelineNoteTool.TheName, "globex");

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(other.IsAllowed);
        Assert.Contains("addTicketReply", other.Reason);
    }

    [Fact]
    public async Task ARecordFoundByItsName_IsCheckedToo()
    {
        // Arrange
        _access.View = (record, _) => record.Id != "acme";
        _directory.Setup(directory => directory.SearchAsync("Content", It.IsAny<RecordSearch>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RecordSummary { Id = "acme", Title = "Acme Corp" }]);

        // Act & Assert
        Assert.False((await DecideAsync(GetTimelineTool.TheName, null, "Acme Corp")).IsAllowed);
    }

    [Fact]
    public async Task ACallThatNamesNoRecord_IsLeftToTheTool_WhichAsksForOne()
    {
        // Arrange
        _access.View = (_, _) => false;

        // Act & Assert
        Assert.True((await DecideAsync(GetTimelineTool.TheName, null)).IsAllowed);
    }

    private async Task<AIToolAccessDecision> DecideAsync(string toolName, string recordId, string lookup = null)
    {
        var collection = AgentToolTestContext.CreateServices();
        collection.AddSingleton<ITimelineAccessService>(_access);
        collection.AddSingleton(_directory.Object);
        collection.AddSingleton(Mock.Of<ITimelineAccessProvider>(provider => provider.SubjectKind == "Content"));
        using var services = collection.BuildServiceProvider();

        return await AIToolAccessTestServices.DecideAsync(toolName, services, new()
        {
            ["recordKind"] = "Content",
            ["recordId"] = recordId,
            ["lookup"] = lookup,
            ["text"] = "Called back.",
        });
    }
}
