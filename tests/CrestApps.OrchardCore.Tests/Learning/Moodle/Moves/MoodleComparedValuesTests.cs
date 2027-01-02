using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// When two values are the same, and how a person reads them.
/// </summary>
public sealed class MoodleComparedValuesTests
{
    private static readonly MoodleComparisonText _text = new(new MoodleLedgerText(new PassThroughStringLocalizer<MoodleLedgerText>()), new PassThroughStringLocalizer<MoodleComparisonText>());

    [Theory]
    [InlineData(80.0, 80.009, false)]
    [InlineData(80.0, 80.01, true)]
    [InlineData(80.0, 80.02, true)]
    [InlineData(0.0, null, true)]
    [InlineData(null, null, false)]
    public void AGrade_DiffersFromAHundredthOn(double? inMoodle, double? here, bool differs)
        => Assert.Equal(differs, Compare().Percent(MoodleComparedFields.Grade, (decimal?)inMoodle, (decimal?)here).Differs);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(86_400, true)]
    public void ADate_DiffersFromASecondOn(int seconds, bool differs)
    {
        var date = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(differs, Compare().Date(MoodleComparedFields.CompletedOn, date, date.AddSeconds(seconds)).Differs);
    }

    [Fact]
    public void ADate_ThatIsMissingHere_Differs()
        => Assert.True(Compare().Date(MoodleComparedFields.CompletedOn, DateTime.UnixEpoch, null).Differs);

    [Fact]
    public void Values_AreRead_InTheTimeZoneOfTheSite()
    {
        // Arrange: 2 a.m. in UTC is the evening before in New York.
        var plan = new MoodleCarryPlan(new MoodleRecord("kind", "1", new Dictionary<string, string>()));

        // Act
        Compare()
            .Date(MoodleComparedFields.CompletedOn, new DateTime(2026, 1, 10, 2, 0, 0, DateTimeKind.Utc), null)
            .Flag(MoodleComparedFields.SignIn, true, true)
            .Settle(plan);
        var values = _text.Read(plan.Reason);

        // Assert
        Assert.Equal((ImportOutcome.Conflict, MoodleComparisonReasons.Different), (plan.Outcome, plan.Reason.Code));
        Assert.Equal(new DateTime(2026, 1, 9, 21, 0, 0).ToString("G", System.Globalization.CultureInfo.CurrentCulture), values[0].InMoodle);
        Assert.Equal(("nothing", false), (values[0].Here, values[0].IsSame));
        Assert.Equal(("May sign in", "yes", true), (values[1].Field, values[1].InMoodle, values[1].IsSame));
        Assert.DoesNotContain("May sign in", _text.DescribeReason(plan.Reason).Value, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAcceptedDifference_StillSaysWhatDiffers()
    {
        // Arrange
        var reason = new ImportReason(MoodleComparisonReasons.Accepted, [MoodleComparisonReasons.Different, MoodleComparedFields.Grade, "80", "90.5"]);

        // Act
        var value = Assert.Single(_text.Read(reason));

        // Assert
        Assert.Equal(("80%", "90.5%", false), (value.InMoodle, value.Here, value.IsSame));
    }

    private static MoodleComparison Compare()
    {
        var clock = new Clock();

        return new MoodleComparison(clock, clock.GetTimeZone("America/New_York"));
    }
}
