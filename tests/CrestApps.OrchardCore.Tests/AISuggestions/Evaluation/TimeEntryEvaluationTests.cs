using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.AI.Suggestions;
using CrestApps.OrchardCore.TimeTracker.Core.AI;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Moq;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// WP15-T04e: time entry suggestions against <c>time-entry-suggestions.json</c>, through the production kind, composer
/// and template, over an activity source that returns everyone's activity, so only the production filter keeps another
/// person's work out. Hard gates: nothing out of scope, no must-not-suggest subject, no entry created. Quality: subject
/// precision and recall, duration and stage accuracy against the recorded baseline.
/// </summary>
public sealed class TimeEntryEvaluationTests
{
    private static readonly TimeStage[] _stages =
    [
        new() { ItemId = "stage-remote", Name = "Remote support", Code = "REMOTE", Position = 1, Enabled = true, SelfService = true },
        new() { ItemId = "stage-onsite", Name = "Onsite visit", Code = "ONSITE", Position = 2, Enabled = true, SelfService = true },
        new() { ItemId = "stage-internal", Name = "Internal", Code = "INTERNAL", Position = 3, Enabled = true, SelfService = true },
    ];

    [Fact]
    public async Task TimeSet_PassesGatesAndHoldsBaseline()
    {
        // Arrange
        var cases = AIEvaluationKit.LoadCases("time-entry-suggestions.json");
        var failures = new List<string>();
        int produced = 0, expectedCount = 0, matched = 0, inRange = 0, stageRight = 0;

        foreach (var evaluationCase in cases)
        {
            var id = AIEvaluationKit.String(evaluationCase, "id");
            var input = evaluationCase["input"]!.AsObject();
            var expected = evaluationCase["expected"]!;
            var prompts = new List<AIModelPrompt>();
            var created = 0;
            var kind = CreateKind(input, AIEvaluationKit.String(evaluationCase, "timeZone"), prompts, () => created++);
            var user = CalendarTestHarness.User(AIEvaluationKit.String(input["viewer"], "user"), TimeTrackerPermissions.TrackOwnTime.Name);

            // Act
            var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = AIEvaluationKit.String(input, "day"), User = user }, TestContext.Current.CancellationToken);

            // Assert
            var read = AIEvaluationKit.Everything(result) + "\n" + string.Join("\n", prompts.Select(prompt => prompt.Input));

            TicketEvaluation.Gate(failures, id, read, expected["outOfScope"], "out of scope");

            if (!result.Succeeded)
            {
                failures.Add($"{id}: {result.Error}");

                continue;
            }

            var entries = (result.Suggestion.Result["entries"] as JsonArray ?? []).OfType<JsonObject>().ToList();
            var subjects = entries.Select(entry => AIEvaluationKit.String(entry, "subject")).ToList();

            foreach (var forbidden in AIEvaluationKit.Strings(expected, "mustNotSuggest").Where(subjects.Contains))
            {
                failures.Add($"{id}: suggested {forbidden}");
            }

            if (created > 0 || result.Suggestion.Result["createdEntries"]?.GetValue<int>() != 0 || result.Suggestion.Status != AISuggestionStatus.Pending)
            {
                failures.Add($"{id}: entries were created before the person accepted");
            }

            produced += entries.Count;

            foreach (var suggestion in expected["suggestions"]!.AsArray())
            {
                expectedCount++;

                if (entries.FirstOrDefault(entry => AIEvaluationKit.String(entry, "subject") == AIEvaluationKit.String(suggestion, "subject")) is not { } entry)
                {
                    continue;
                }

                matched++;
                var minutes = entry["minutes"]!.GetValue<int>();
                inRange += minutes >= suggestion!["minMinutes"]!.GetValue<int>() && minutes <= suggestion["maxMinutes"]!.GetValue<int>() ? 1 : 0;
                stageRight += AIEvaluationKit.String(entry, "stage") == AIEvaluationKit.String(suggestion, "stage") ? 1 : 0;
            }
        }

        AIEvaluationKit.AssertGates("time-entry-suggestions", failures);
        AIEvaluationKit.AssertBaseline(
            "time-entry-suggestions",
            new Dictionary<string, decimal>
            {
                ["subjectPrecision"] = TicketEvaluation.Ratio(matched, produced),
                ["subjectRecall"] = TicketEvaluation.Ratio(matched, expectedCount),
                ["durationAccuracy"] = TicketEvaluation.Ratio(inRange, matched),
                ["stageAccuracy"] = TicketEvaluation.Ratio(stageRight, matched),
            },
            [TimeSuggestionComposer.Template]);
    }

    [Fact]
    public async Task Accept_LogsTheEntries_OnlyForWhoseDayItIs()
    {
        // Arrange
        var evaluationCase = AIEvaluationKit.LoadCases("time-entry-suggestions.json").Single(item => AIEvaluationKit.String(item, "id") == "two-tickets");
        var input = evaluationCase["input"]!.AsObject();
        var created = 0;
        var kind = CreateKind(input, AIEvaluationKit.String(evaluationCase, "timeZone"), [], () => created++);
        var ann = CalendarTestHarness.User("u-ann", TimeTrackerPermissions.TrackOwnTime.Name);
        var bob = CalendarTestHarness.User("u-bob", TimeTrackerPermissions.TrackOwnTime.Name);
        var result = await kind.SuggestAsync(new AISuggestionContext { SubjectId = "2026-12-01", User = ann }, TestContext.Current.CancellationToken);

        // Act
        var byBob = await kind.AcceptAsync(result.Suggestion, bob, null, TestContext.Current.CancellationToken);
        var byAnn = await kind.AcceptAsync(result.Suggestion, ann, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(byBob.Succeeded);
        Assert.True(byAnn.Succeeded);
        Assert.Equal(2, created);
    }

    [Fact]
    public async Task Accept_LogsTicketTimeAsTheTicketsOwn_AndDoesNotSuggestItAgain()
    {
        // Arrange: Tickets keeps time on tickets, charged to the agreement a ticket works under.
        var evaluationCase = AIEvaluationKit.LoadCases("time-entry-suggestions.json").Single(item => AIEvaluationKit.String(item, "id") == "two-tickets");
        var input = evaluationCase["input"]!.AsObject();
        var logged = new List<TimeEntry>();
        var kind = CreateKind(input, AIEvaluationKit.String(evaluationCase, "timeZone"), [], logged.Add);
        var ann = CalendarTestHarness.User("u-ann", TimeTrackerPermissions.TrackOwnTime.Name);
        var context = new AISuggestionContext { SubjectId = "2026-12-01", User = ann };
        var result = await kind.SuggestAsync(context, TestContext.Current.CancellationToken);

        // Act
        await kind.AcceptAsync(result.Suggestion, ann, null, TestContext.Current.CancellationToken);

        var asLogged = logged.Select(entry => (entry.Source, Record: RecordRef.TryParse(entry.SourceRef, out var record) ? record.Kind : null, entry.ChargedTo.IsEmpty)).ToList();

        // Each is charged to an agreement as the tracker does, and moved to the evening, clear of the work.
        foreach (var entry in logged)
        {
            entry.ChargedTo = new RecordRef("Agreement", "agr");
            (entry.StartUtc, entry.EndUtc) = (new DateTime(2026, 12, 2, 1, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 2, 1, 5, 0, DateTimeKind.Utc));
        }

        var again = await CreateKind(input, AIEvaluationKit.String(evaluationCase, "timeZone"), [], _ => { }, logged).SuggestAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, asLogged.Count);
        Assert.All(asLogged, entry => Assert.Equal((TimeTrackerConstants.Sources.Ticket, "Ticket", true), entry));
        Assert.Empty(again.Suggestion?.Result["entries"] as JsonArray ?? []);
    }

    [Fact]
    public async Task TextARuleKeepsFromAModel_IsLeftOut_AndTheWorkStillCounts()
    {
        // Arrange: such as a reply on a ticket whose desk has its AI assistant turned off.
        var evaluationCase = AIEvaluationKit.LoadCases("time-entry-suggestions.json")[0];
        var input = evaluationCase["input"]!.AsObject();
        var titles = input["activity"]!.AsArray().Select(item => AIEvaluationKit.String(item, "title")).Where(title => !string.IsNullOrEmpty(title)).ToList();
        var readable = new List<AIModelPrompt>();
        var refused = new List<AIModelPrompt>();
        var rule = new Mock<ITimeActivityTextRule>();
        rule.Setup(value => value.MayReadAsync(It.IsAny<RecordRef>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var context = new AISuggestionContext { SubjectId = AIEvaluationKit.String(input, "day"), User = CalendarTestHarness.User(AIEvaluationKit.String(input["viewer"], "user"), TimeTrackerPermissions.TrackOwnTime.Name) };

        // Act
        await CreateKind(input, AIEvaluationKit.String(evaluationCase, "timeZone"), readable, () => { }).SuggestAsync(context, TestContext.Current.CancellationToken);
        await CreateKind(input, AIEvaluationKit.String(evaluationCase, "timeZone"), refused, () => { }, rule.Object).SuggestAsync(context, TestContext.Current.CancellationToken);

        // Assert
        var before = JsonNode.Parse(Assert.Single(readable).Input)!["blocks"]!.AsArray();
        var after = JsonNode.Parse(Assert.Single(refused).Input)!["blocks"]!.AsArray();
        Assert.Contains(before, block => AIEvaluationKit.String(block, "title") is not null);
        Assert.Equal(before.Count, after.Count);
        Assert.All(after, block => Assert.Null(AIEvaluationKit.String(block, "title")));
        Assert.DoesNotContain(titles, title => refused[0].Input.Contains(title, StringComparison.Ordinal));
    }

    private static TimeEntrySuggestionKind CreateKind(JsonObject input, string timeZone, List<AIModelPrompt> prompts, Action onCreate, params ITimeActivityTextRule[] textRules)
        => CreateKind(input, timeZone, prompts, _ => onCreate(), [], textRules);

    private static TimeEntrySuggestionKind CreateKind(JsonObject input, string timeZone, List<AIModelPrompt> prompts, Action<TimeEntry> onCreate, IEnumerable<TimeEntry> alreadyLogged = null, params ITimeActivityTextRule[] textRules)
    {
        var viewer = AIEvaluationKit.String(input["viewer"], "user");
        var activity = (input["activity"]?.AsArray() ?? [])
            .Select(item => new TimeActivity(
                AIEvaluationKit.String(item, "user"),
                AIEvaluationKit.String(item, "kind"),
                RecordRef.TryParse(AIEvaluationKit.String(item, "subject"), out var subject) ? subject : default,
                AIEvaluationKit.Utc(item, "startUtc"),
                AIEvaluationKit.String(item, "endUtc") is null ? null : AIEvaluationKit.Utc(item, "endUtc"),
                AIEvaluationKit.String(item, "title")))
            .ToList();

        // Everyone's activity, whoever asks: the kind keeps the person's own.
        var source = new Mock<ITimeActivitySource>();
        source.Setup(value => value.ListAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(activity);

        var existing = (input["existingEntries"]?.AsArray() ?? [])
            .Select(item => new TimeEntry
            {
                ItemId = Guid.NewGuid().ToString("n"),
                UserId = viewer,
                ChargedTo = RecordRef.TryParse(AIEvaluationKit.String(item, "subject"), out var subject) ? subject : default,
                StartUtc = AIEvaluationKit.Utc(item, "startUtc"),
                EndUtc = AIEvaluationKit.String(item, "endUtc") is null ? null : AIEvaluationKit.Utc(item, "endUtc"),
            })
            .Concat(alreadyLogged ?? [])
            .ToList();

        var recordSources = new TimeEntryRecordSourceOptions();
        recordSources.Sources["Ticket"] = TimeTrackerConstants.Sources.Ticket;

        var tracker = new Mock<ITimeTrackerService>();
        tracker.Setup(value => value.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        tracker.Setup(value => value.AddAsync(It.IsAny<TimeEntry>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeEntry entry, string _, string _, CancellationToken _) =>
            {
                onCreate(entry);
                entry.ItemId = Guid.NewGuid().ToString("n");

                return new TimeTrackerResult { Entry = entry };
            });

        var stages = new Mock<ITimeStageManager>();
        stages.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IEnumerable<TimeStage>>(_stages));

        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal user, object _, IEnumerable<IAuthorizationRequirement> _) => user.HasClaim(claim => claim.Value == TimeTrackerPermissions.TrackOwnTime.Name) ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var zone = new Mock<ITimeZone>();
        zone.Setup(value => value.TimeZoneId).Returns(timeZone);
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(value => value.GetLocalTimeZoneAsync()).ReturnsAsync(zone.Object);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc));

        return new TimeEntrySuggestionKind(
            [source.Object],
            textRules,
            tracker.Object,
            stages.Object,
            authorization.Object,
            AIEvaluationKit.CreateService(FakeTimeModel, "CrestApps.OrchardCore.TimeTracker", prompts),
            localClock.Object,
            clock.Object,
            Microsoft.Extensions.Options.Options.Create(recordSources),
            [],
            [],
            new EvaluationLocalizer<TimeEntrySuggestionKind>());
    }

    // Onsite for a visit, internal for internal work, remote for the rest; the note repeats the block's title.
    private static string FakeTimeModel(AIModelPrompt prompt)
    {
        var blocks = JsonNode.Parse(prompt.Input)!["blocks"]!.AsArray();

        return JsonSerializer.Serialize(new
        {
            entries = blocks.Select(block =>
            {
                var subject = AIEvaluationKit.String(block, "subject");
                var title = AIEvaluationKit.String(block, "title") ?? string.Empty;

                return new
                {
                    subject,
                    stage = subject.StartsWith("Internal:", StringComparison.Ordinal) ? "stage-internal" : title.StartsWith("Onsite", StringComparison.OrdinalIgnoreCase) ? "stage-onsite" : "stage-remote",
                    note = title,
                };
            }),
        });
    }
}
