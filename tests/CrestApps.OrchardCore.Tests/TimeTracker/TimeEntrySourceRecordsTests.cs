using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Moq;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// A Time Entries row names the record its time was logged on, such as "PT-00001 Install the server" rather than
/// "ProjectTask", and only when the viewer may open it: otherwise it shows the kind of record alone.
/// </summary>
public sealed class TimeEntrySourceRecordsTests
{
    [Fact]
    public async Task Rows_NameTheRecordsTheViewerMayOpen_AndOnlyTheKindOfTheOthers()
    {
        // Arrange
        var viewer = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "viewer")], "test"));
        var source = new Mock<IRecordSource>();
        source.SetupGet(s => s.Kind).Returns("ProjectTask");
        source.SetupGet(s => s.DisplayName).Returns(LocalizationSource.Create("Project Task"));
        source
            .Setup(s => s.GetSummariesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<string> ids, CancellationToken _) => ids.ToDictionary(id => id, id => new RecordSummary
            {
                Id = id,
                Title = id == "mine" ? "PT-00001 Install the server" : "PT-00002 Secret migration",
                AdminUrl = $"~/Admin/projects/tasks/edit/{id}",
            }));
        source
            .Setup(s => s.CanViewAsync(viewer, "mine", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        source
            .Setup(s => s.CanViewAsync(viewer, "theirs", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var directory = new RecordDirectory([source.Object]);
        TimeEntry[] entries =
        [
            new() { SourceRef = "ProjectTask:mine" },
            new() { SourceRef = "ProjectTask:theirs" },
            new() { SourceRef = "Unknown:x" },
            new() { SourceRef = null },
        ];

        // Act
        var (records, kindNames) = await TimeEntrySourceRecords.ResolveAsync(directory, new PassThroughStringLocalizerFactory(), viewer, entries, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("PT-00001 Install the server", Assert.Single(records).Value.Title);
        Assert.True(records.ContainsKey(new RecordRef("ProjectTask", "mine")));
        Assert.DoesNotContain(records.Values, record => record.Title.Contains("Secret", StringComparison.Ordinal));
        Assert.Equal("Project Task", kindNames["ProjectTask"]);
        Assert.False(kindNames.ContainsKey("Unknown"));
    }

    [Fact]
    public async Task Rows_WithoutRecords_OrWithoutTheDirectory_NameNothing()
    {
        // Act
        var (none, noKinds) = await TimeEntrySourceRecords.ResolveAsync(null, new PassThroughStringLocalizerFactory(), new ClaimsPrincipal(), [new TimeEntry { SourceRef = "ProjectTask:a" }], TestContext.Current.CancellationToken);
        var (empty, emptyKinds) = await TimeEntrySourceRecords.ResolveAsync(new RecordDirectory([]), new PassThroughStringLocalizerFactory(), new ClaimsPrincipal(), [new TimeEntry()], TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(none);
        Assert.Empty(noKinds);
        Assert.Empty(empty);
        Assert.Empty(emptyKinds);
    }
}
