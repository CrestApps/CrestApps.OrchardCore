using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.TimeTracker;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.AI.Suggestions;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AISuggestions;

/// <summary>
/// Accepting a time suggestion saves each entry as the module that keeps its record logs time: with that module's source
/// and source ref, and charged to nothing, so the charge resolvers and the record's totals see it.
/// </summary>
public sealed class TimeEntrySuggestionAcceptTests
{
    private const string UserId = "u-ann";

    private static readonly DateTime _day = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly List<TimeEntry> _entries = [];
    private readonly ClaimsPrincipal _user = CalendarTestHarness.User(UserId, TimeTrackerPermissions.TrackOwnTime.Name);

    [Fact]
    public async Task Accept_OnARecordWithAnOwner_IsSavedAsTheOwnersTime()
    {
        // Arrange
        var kind = CreateKind([]);

        // Act
        var result = await kind.AcceptAsync(Suggestion("Ticket:t-1"), _user, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        var entry = Assert.Single(_entries);
        Assert.Equal((TimeTrackerConstants.Sources.Ticket, TicketTime.SourceRefOf("t-1")), (entry.Source, entry.SourceRef));
        Assert.True(entry.ChargedTo.IsEmpty);
    }

    [Fact]
    public async Task Accept_OnARecordWithoutAnOwner_NamesTheRecord()
    {
        // Arrange
        var kind = CreateKind([]);

        // Act
        var result = await kind.AcceptAsync(Suggestion("Asset:a-1"), _user, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        var entry = Assert.Single(_entries);
        Assert.Equal((TimeTrackerConstants.Sources.Self, "Asset:a-1"), (entry.Source, entry.SourceRef));
        Assert.True(entry.ChargedTo.IsEmpty);
    }

    [Fact]
    public async Task Suggest_AfterAccepting_LeavesTheRecordOut_WhateverItsTimeIsChargedTo()
    {
        // Arrange: another reply on the ticket later that day, and the accepted time charged to the ticket's agreement.
        var kind = CreateKind([Reply("t-1", 9), Reply("t-1", 14), Reply("t-2", 15)]);
        await kind.AcceptAsync(Suggestion("Ticket:t-1"), _user, null, TestContext.Current.CancellationToken);
        Assert.Single(_entries).ChargedTo = new RecordRef(AgreementsConstants.RecordKind, "agr-1");

        // Act
        var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = "2026-12-01", User = _user }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        var suggested = Assert.Single(result.Suggestion.Result["entries"].AsArray());
        Assert.Equal("Ticket:t-2", suggested["subject"].GetValue<string>());
    }

    [Fact]
    public async Task Accept_WhenNothingCanBeLogged_FailsWithTheReason()
    {
        // Arrange
        var kind = CreateKind([], refusal: "The project is closed.");

        // Act
        var result = await kind.AcceptAsync(Suggestion("Ticket:t-1", "Ticket:t-2"), _user, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal("The project is closed.", result.Error);
        Assert.Empty(_entries);
    }

    private static TimeActivity Reply(string ticketId, int hour)
        => new(UserId, "TicketReply", new RecordRef(TicketsConstants.RecordKind, ticketId), _day.AddHours(hour), null, "Reply");

    private static AISuggestion Suggestion(params string[] subjects)
        => new()
        {
            ItemId = "suggestion-1",
            Kind = TimeEntrySuggestionKind.KindName,
            Subject = new RecordRef(TimeEntrySuggestionKind.DaySubjectKind, "2026-12-01"),
            UserId = UserId,
            Result = new JsonObject
            {
                ["entries"] = new JsonArray([.. subjects.Select((subject, index) => new JsonObject
                {
                    ["subject"] = subject,
                    ["stage"] = "stage-remote",
                    ["startUtc"] = _day.AddHours(9 + index).ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                    ["endUtc"] = _day.AddHours(9 + index).AddMinutes(30).ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                    ["note"] = "Work",
                })]),
            },
        };

    private TimeEntrySuggestionKind CreateKind(IReadOnlyList<TimeActivity> activity, string refusal = null)
    {
        var source = new Mock<ITimeActivitySource>();
        source.Setup(value => value.ListAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(activity);

        var tracker = new Mock<ITimeTrackerService>();
        tracker.Setup(value => value.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => _entries);
        tracker.Setup(value => value.AddAsync(It.IsAny<TimeEntry>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeEntry entry, string _, string _, CancellationToken _) =>
            {
                if (refusal is not null)
                {
                    return TimeTrackerResult.Fail(refusal);
                }

                entry.ItemId = "entry-" + _entries.Count;
                _entries.Add(entry);

                return new TimeTrackerResult { Entry = entry };
            });

        var stages = new Mock<ITimeStageManager>();
        stages.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IEnumerable<TimeStage>>([new TimeStage { ItemId = "stage-remote", Name = "Remote support", Code = "REMOTE", Enabled = true, SelfService = true }]));

        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>())).ReturnsAsync(AuthorizationResult.Success());

        var zone = new Mock<ITimeZone>();
        zone.Setup(value => value.TimeZoneId).Returns("UTC");
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(value => value.GetLocalTimeZoneAsync()).ReturnsAsync(zone.Object);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(_day.AddDays(1));

        return new TimeEntrySuggestionKind(
            [source.Object],
            [new TicketTimeEntryRecordOwner()],
            tracker.Object,
            stages.Object,
            authorization.Object,
            AIEvaluationKit.CreateService(_ => JsonSerializer.Serialize(new { entries = Array.Empty<object>() }), "CrestApps.OrchardCore.TimeTracker", []),
            localClock.Object,
            clock.Object,
            new EvaluationLocalizer<TimeEntrySuggestionKind>());
    }
}
