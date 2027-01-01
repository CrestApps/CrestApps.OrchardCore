namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// What the calculator says about the tickets and times a task is most likely to get wrong, worked out by hand.
/// </summary>
public sealed class ServiceAnswersTests
{
    private static readonly DateTime _now = ReferenceCompanyOptions.DefaultMoment;

    private readonly ServiceAnswers _answers = new ReferenceAnswers(ReferenceTables.Load()).Service;

    // The desk is open from 8:00, so an hour of Monday has passed. What came at the weekend counts from Monday.
    [Theory]
    [InlineData("tk-granite-desks", "FirstResponse", "09:20")]
    [InlineData("tk-redbud-shelf", "FirstResponse", "10:00")]
    [InlineData("tk-evergreen-late-fee", "FirstResponse", "12:00")]
    [InlineData("tk-ironwood-saw", "FirstResponse", "10:30")]
    [InlineData("tk-lakeline-wheels", "FirstResponse", "11:10")]
    [InlineData("tk-lakeline-wheels-again", "FirstResponse", "12:12")]
    [InlineData("tk-tidewater-statement", "FirstResponse", null)]
    [InlineData("tk-maple-lamps", "NextResponse", "10:10")]
    [InlineData("tk-marigold-boards", "FirstResponse", null)]
    [InlineData("tk-juniper-entrance", "Resolution", null)]
    public void TargetMissedBeforeLunch_IsDueAtTheTimeWorkedOutByHand(string key, string metric, string time)
    {
        var target = _answers.Tickets[key].MissedBefore(_now, _now.Date.AddHours(13)).SingleOrDefault(target => target.Metric == metric);

        Assert.Equal(time is null ? null : _now.Date + TimeSpan.Parse(time, System.Globalization.CultureInfo.InvariantCulture), target?.DueAt);
    }

    [Fact]
    public void TicketsThatMissATargetBeforeLunch_AreTheseOnes()
        => Assert.Equal(
            [
                "tk-atlas-cancel", "tk-dana-refund", "tk-evergreen-late-fee", "tk-granite-desks", "tk-ironwood-saw", "tk-lakeline-wheels", "tk-lakeline-wheels-again",
                "tk-maple-lamps", "tk-prairie-sky-instructions", "tk-redbud-shelf", "tk-riverside-stool", "tk-sunset-first-aid",
            ],
            _answers.MissedBefore(_now.Date.AddHours(13)).Keys.Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("tk-copper-kettle-late", "FirstResponse")]
    [InlineData("tk-maple-lamps", "Resolution")]
    public void TargetMissedBeforeToday_IsNotAmongThem(string key, string metric)
    {
        Assert.Contains(_answers.Tickets[key].Missed(_now), target => target.Metric == metric);
        Assert.DoesNotContain(_answers.Tickets[key].MissedBefore(_now, _now.Date.AddHours(13)), target => target.Metric == metric);
    }

    [Fact]
    public void TicketThatWaitsForTheCustomer_MissesNothing()
        => Assert.Empty(_answers.Tickets["tk-juniper-entrance"].Missed(_now));

    [Fact]
    public void TicketAnsweredAgainAfterItWasSolved_IsOpenAgain()
        => Assert.Equal("Open", _answers.Tickets["tk-riverside-stool"].Status);

    [Fact]
    public void FirstTimeForAnInstallation_IsTomorrowAfternoon()
    {
        // A visit is booked a day ahead, so Tuesday counts from nine. Andre has his two installations then, and Kira has one
        // until noon and is free again half an hour later.
        var slot = _answers.FreeSlots("installation", new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 18))[0];

        Assert.Equal(new DateTime(2026, 12, 8, 13, 0, 0), slot.StartsAt);
        Assert.Equal(["kira-johansson"], slot.Technicians);
    }
}
