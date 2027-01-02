using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Moq;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The records that stay in Moodle are in the report too, each with the name a person knows it by.
/// </summary>
public sealed class MoodleUnmovedCarrierTests
{
    private const string Kind = "forum_posts";

    [Fact]
    public async Task EveryRecord_IsLeftOut_WithANameAndItsCourse()
    {
        // Arrange
        var ledger = new Mock<IImportLedger>();
        ledger
            .Setup(value => value.FindAsync(It.IsAny<IReadOnlyCollection<OrchardCore.Records.ExternalRecordKey>>(), It.IsAny<ImportRun>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<OrchardCore.Records.ExternalRecordKey> keys, ImportRun _, CancellationToken _) => keys.ToDictionary(key => key, key => new ImportLedgerEntry { Label = "Ada" }));
        var context = new MoodleCarryContext(new ImportRun { ItemId = "run", SourceSystem = "moodle:test" }, new StubRecordSource(), null, ledger.Object);
        var carrier = new MoodleUnmovedCarrier(Kind, 10);

        // Act
        var plans = await carrier.PlanAsync(
            context,
            [
                new MoodleRecord(Kind, "1", new Dictionary<string, string> { ["subject"] = "Hello", ["course"] = "7", ["userid"] = "3" }),
                new MoodleRecord(Kind, "2", new Dictionary<string, string> { ["userid"] = "3", ["courseid"] = "8" }),
                new MoodleRecord(Kind, "3", new Dictionary<string, string>()),
            ],
            TestContext.Current.CancellationToken);

        // Assert
        Assert.All(plans, plan => Assert.Equal((ImportOutcome.NotCarried, MoodleReasons.KindNotMoved), (plan.Outcome, plan.Reason.Code)));
        Assert.Equal(["Hello", "Ada", null], plans.Select(plan => plan.Label));
        Assert.Equal(["7", "8", null], plans.Select(plan => plan.GroupId));
    }
}
