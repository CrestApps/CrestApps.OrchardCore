using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// The hours, days and holidays of the places a person can be in.
/// </summary>
public sealed class CallingHoursRuleTests
{
    private const string Eastern = "America/New_York";
    private const string Central = "America/Chicago";
    private const string Mountain = "America/Denver";
    private const string Arizona = "America/Phoenix";
    private const string Pacific = "America/Los_Angeles";
    private const string Newfoundland = "America/St_Johns";

    [Theory]
    // Florida: 8 a.m. to 8 p.m.
    [InlineData("US-FL", Eastern, "2026-11-10T07:59:59", "2026-11-10T08:00:00")]
    [InlineData("US-FL", Eastern, "2026-11-10T08:00:00", null)]
    [InlineData("US-FL", Eastern, "2026-11-10T19:59:59", null)]
    [InlineData("US-FL", Eastern, "2026-11-10T20:00:00", "2026-11-11T08:00:00")]
    [InlineData("US-FL", Eastern, "2026-11-10T20:00:01", "2026-11-11T08:00:00")]
    // The same hours in Florida's other zone.
    [InlineData("US-FL", Central, "2026-11-10T19:59:59", null)]
    [InlineData("US-FL", Central, "2026-11-10T20:00:00", "2026-11-11T08:00:00")]
    // Both sides of both daylight-saving changes: the clock on the wall decides, not the hours that passed.
    [InlineData("US-FL", Eastern, "2026-03-07T20:00:00", "2026-03-08T08:00:00")]
    [InlineData("US-FL", Eastern, "2026-03-08T07:59:59", "2026-03-08T08:00:00")]
    [InlineData("US-FL", Eastern, "2026-10-31T20:00:00", "2026-11-01T08:00:00")]
    [InlineData("US-FL", Eastern, "2026-11-01T08:00:00", null)]
    // Texas: noon on a Sunday, 9 a.m. on other days.
    [InlineData("US-TX", Central, "2026-11-08T11:59:59", "2026-11-08T12:00:00")]
    [InlineData("US-TX", Central, "2026-11-08T12:00:00", null)]
    [InlineData("US-TX", Central, "2026-11-09T08:59:59", "2026-11-09T09:00:00")]
    [InlineData("US-TX", Central, "2026-11-07T21:00:00", "2026-11-08T12:00:00")]
    // Pennsylvania changed its hours on Sunday, 18 October 2026.
    [InlineData("US-PA", Eastern, "2026-10-16T20:59:59", null)]
    [InlineData("US-PA", Eastern, "2026-10-17T20:59:59", null)]
    [InlineData("US-PA", Eastern, "2026-10-18T12:00:00", "2026-10-19T09:00:00")]
    [InlineData("US-PA", Eastern, "2026-10-19T08:59:59", "2026-10-19T09:00:00")]
    [InlineData("US-PA", Eastern, "2026-10-19T18:59:59", null)]
    [InlineData("US-PA", Eastern, "2026-10-19T19:00:00", "2026-10-20T09:00:00")]
    // Its holidays: Thanksgiving, and a Christmas on a Friday before a Saturday that is open.
    [InlineData("US-PA", Eastern, "2026-11-26T12:00:00", "2026-11-27T09:00:00")]
    [InlineData("US-PA", Eastern, "2026-12-25T12:00:00", "2026-12-26T09:00:00")]
    // Rhode Island: shorter on a Saturday, closed on a Sunday.
    [InlineData("US-RI", Eastern, "2026-11-14T17:00:00", "2026-11-16T09:00:00")]
    // A state with the federal hours only.
    [InlineData("US-AZ", Arizona, "2026-11-10T20:59:59", null)]
    [InlineData("US-AZ", Arizona, "2026-11-10T21:00:00", "2026-11-11T08:00:00")]
    // In summer the Navajo Nation is an hour ahead of the rest of Arizona.
    [InlineData("US-AZ", Mountain, "2026-07-14T07:59:59", "2026-07-14T08:00:00")]
    public void AMarketingCall_IsMadeOnlyInTheHoursOfThePlace(string place, string timeZoneId, string localTime, string opens)
    {
        // Act
        var decision = Evaluate(Selling(), Facts().With(At((place, [timeZoneId]))), Local(timeZoneId, localTime));

        // Assert
        Assert.Equal(opens is null ? OutboundOutcome.Allowed : OutboundOutcome.NotBefore, decision.Outcome);
        Assert.Equal(opens is null ? null : Local(timeZoneId, opens), decision.NotBeforeUtc);
    }

    [Theory]
    [InlineData("2026-11-13T21:29:59", null)]
    [InlineData("2026-11-13T21:30:00", "2026-11-14T10:00:00")]
    [InlineData("2026-11-14T17:59:59", null)]
    [InlineData("2026-11-14T18:00:00", "2026-11-15T10:00:00")]
    [InlineData("2026-11-15T18:00:00", "2026-11-16T09:00:00")]
    public void ACallToNewfoundland_FollowsTheCanadianHoursInItsHalfHourZone(string localTime, string opens)
    {
        // Act
        var decision = Evaluate(Selling(), Facts().With(At(("CA-NL", [Newfoundland]))), Local(Newfoundland, localTime));

        // Assert
        Assert.Equal(opens is null ? OutboundOutcome.Allowed : OutboundOutcome.NotBefore, decision.Outcome);
        Assert.Equal(opens is null ? null : Local(Newfoundland, opens), decision.NotBeforeUtc);
    }

    [Theory]
    [InlineData("10:59:59", "2026-11-10T11:00:00")]
    [InlineData("11:00:00", null)]
    [InlineData("20:59:59", null)]
    [InlineData("21:00:00", "2026-11-11T11:00:00")]
    public void APersonWhoCanBeInTwoPlaces_IsCalledOnlyWhenBothAreOpen(string easternTime, string opens)
    {
        // Arrange: neither Georgia nor Idaho has hours of its own.
        var facts = Facts().With(At(("US-GA", [Eastern]), ("US-ID", [Pacific])));

        // Act
        var decision = Evaluate(Selling(), facts, Local(Eastern, $"2026-11-10T{easternTime}"));

        // Assert
        Assert.Equal(opens is null ? OutboundOutcome.Allowed : OutboundOutcome.NotBefore, decision.Outcome);
        Assert.Equal(opens is null ? null : Local(Eastern, opens), decision.NotBeforeUtc);
    }

    [Fact]
    public void TheFirstTime_IsInsideTheHoursOfEveryPlace()
    {
        // Arrange: Florida closes at 8 p.m. Eastern; noon in Texas on Sunday is 1 p.m. in Florida.
        var facts = Facts().With(At(("US-FL", [Eastern]), ("US-TX", [Central])));

        // Act
        var decision = Evaluate(Selling(), facts, Local(Eastern, "2026-11-07T20:30:00"));

        // Assert
        Assert.Equal(Local(Central, "2026-11-08T12:00:00"), decision.NotBeforeUtc);
    }

    [Theory]
    [InlineData(ConsentPurposes.Informational)]
    [InlineData(ConsentPurposes.ServiceTransfer)]
    [InlineData(ConsentPurposes.SecurityCode)]
    public void AContactThatSellsNothing_IsNotHeldToTheMarketingHours(string purpose)
    {
        // Act
        var decision = Evaluate(Selling() with { Purpose = purpose }, Facts("US-FL"), Local(Eastern, "2026-11-10T22:00:00"));

        // Assert
        Assert.Equal(OutboundOutcome.Allowed, decision.Outcome);
    }

    [Fact]
    public void APermission_EndsWithTheHours()
    {
        // Act
        var decision = Evaluate(Selling(), Facts("US-GA"), Local(Eastern, "2026-11-10T20:59:50"));

        // Assert
        Assert.Equal(OutboundOutcome.Allowed, decision.Outcome);
        Assert.Equal(Local(Eastern, "2026-11-10T21:00:00"), decision.ValidUntilUtc);
    }

    [Fact]
    public void TheSitesOwnHours_AreKeptOnTopOfTheLaw()
    {
        // Arrange
        var schedule = new HoursSchedule { TimeZoneId = Eastern };
        schedule.Windows.Add(new HoursWindow { Day = DayOfWeek.Tuesday, OpenMinute = 10 * 60, CloseMinute = 16 * 60 });
        var own = new OwnHoursFact { Schedules = [new OwnHoursSchedule { Name = "Sales desk", Schedule = schedule }] };
        var facts = Facts("US-GA").With(OutboundFact.Known(OutboundFactKeys.OwnHours, own));

        // Act
        var open = Evaluate(Selling(), facts, Local(Eastern, "2026-11-10T10:00:00"));
        var closed = Evaluate(Selling(), facts, Local(Eastern, "2026-11-10T16:00:00"));

        // Assert
        Assert.Equal(OutboundOutcome.Allowed, open.Outcome);
        Assert.Equal(OutboundReasonCodes.OutsideOwnHours, closed.ReasonCode);
        Assert.Equal(Local(Eastern, "2026-11-17T10:00:00"), closed.NotBeforeUtc);
    }

    [Fact]
    public void AnAutomatedCallToAPlaceThatProclaimsItsHolidays_StopsWhenTheyAreNoLongerKnown()
    {
        // Arrange: Louisiana's governor names the holidays of each year.
        var request = Selling(OutboundTechnology.AutomatedDialing);

        // Act
        var known = Evaluate(request, Facts("US-LA"), Local(Central, "2027-12-30T12:00:00"));
        var unknown = Evaluate(request, Facts("US-LA"), Local(Central, "2028-01-04T12:00:00"));

        // Assert
        Assert.Equal(OutboundOutcome.Allowed, known.Outcome);
        Assert.Equal(OutboundOutcome.Refused, unknown.Outcome);
        Assert.Equal(OutboundReasonCodes.RuleExpired, unknown.ReasonCode);
    }

    [Fact]
    public void ARecordedCall_FollowsTheHoursForMachines()
    {
        // Arrange: Maine lets a machine call on weekdays until 5 p.m. only.
        var request = Selling(OutboundTechnology.PrerecordedVoice);
        var consent = Agreed(new ConsentGrantFact
        {
            GrantId = "grant",
            Kind = CrestApps.OrchardCore.Consent.Grants.ConsentGrantKind.ExpressWritten,
            Channel = ConsentChannels.Phone,
            Purposes = [ConsentPurposes.Marketing],
            Technologies = [nameof(OutboundTechnology.PrerecordedVoice)],
        });
        var now = Local(Eastern, "2026-11-13T17:30:00");

        // Act
        var machine = Evaluate(request, Facts("US-ME").With(consent), now);
        var person = Evaluate(Selling(), Facts("US-ME").With(consent), now);

        // Assert
        Assert.Equal(Local(Eastern, "2026-11-16T09:00:00"), machine.NotBeforeUtc);
        Assert.Equal(OutboundOutcome.Allowed, person.Outcome);
    }
}
