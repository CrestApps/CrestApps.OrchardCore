using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.AI.Access;
using CrestApps.OrchardCore.Tickets.AI.Batches;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Tickets.AI;

/// <summary>
/// The ticket tools on a real store: what a search by due time finds, what a change, a merge, a link, a decision and
/// logged time leave behind, and that a call which can't be read changes nothing.
/// </summary>
public sealed class TicketToolsTests
{
    private static readonly DateTime _now = CalendarTestHarness.Now;

    [Fact]
    public async Task TheApprovalCard_NamesTheTicketAndWhoReadsTheReply()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var broken = await OpenAsync(kit, "Broken printer", "lee@example.com");
        var same = await OpenAsync(kit, "Printer again", "lee@example.com");
        var (number, other) = ((await PartAsync(kit, broken)).Number, (await PartAsync(kit, same)).Number);
        var reply = new ToolCallSentence<TicketCallDescriber>(AddTicketReplyTool.TheName);

        // Act
        var answered = await CallAsync(kit, reply, new { ticket = broken, text = "Try again" });
        var noted = await CallAsync(kit, reply, new { ticket = number, text = "Old model", @internal = true });
        var merged = await CallAsync(kit, new ToolCallSentence<TicketCallDescriber>(MergeTicketsTool.TheName), new { ticket = same, intoTicket = broken });
        var decided = await CallAsync(kit, new ToolCallSentence<TicketCallDescriber>(DecideTicketApprovalTool.TheName), new { ticket = broken, approve = true });
        var unknown = await CallAsync(kit, reply, new { ticket = "T-none", text = "Try again" });

        // Assert
        Assert.Equal($"Send Lee a public reply on ticket {number} 'Broken printer'. It can't be taken back.", answered);
        Assert.Equal($"Add an internal note to ticket {number} 'Broken printer'. Only staff can read it.", noted);
        Assert.Equal($"Merge ticket {other} 'Printer again' into ticket {number} 'Broken printer'. Ticket {other} is closed for good.", merged);
        Assert.Equal($"This will be refused: ticket {number} waits for no approval.", decided);
        Assert.Equal("This will be refused: no ticket has the id or number 'T-none'.", unknown);
    }

    [Fact]
    public async Task AListOfReplies_IsSentOnce_WithoutTheTicketSomebodyWroteOnSince()
    {
        // Arrange
        await using var kit = await CreateAsync(configureServices: services => services
            .AddDistributedMemoryCache()
            .AddSingleton<IDistributedLock>(new LocalLock(NullLogger<LocalLock>.Instance)));
        var first = await OpenAsync(kit, "Broken printer", "lee@example.com");
        var second = await OpenAsync(kit, "Slow laptop", "lee@example.com");
        var third = await OpenAsync(kit, "Lost badge", "lee@example.com");
        var (firstNumber, secondNumber) = ((await PartAsync(kit, first)).Number, (await PartAsync(kit, second)).Number);

        // Act
        var prepared = JsonElement.Parse(await CallAsync(kit, new PrepareTicketRepliesTool(), new
        {
            replies = new object[]
            {
                new { ticket = first, body = "A new one is on its way.", setStatusId = TicketKit.Solved.ItemId },
                new { ticket = secondNumber, body = "Please restart it." },
                new { ticket = second, body = "And once more." },
                new { ticket = third, body = "Not theirs." },
            },
        }, first, second, secondNumber));
        var token = prepared.GetProperty("previewToken").GetString();
        var card = await CallAsync(kit, new ToolCallSentence<TicketCallDescriber>(SendTicketRepliesTool.TheName), new { previewToken = token });
        await CallAsync(kit, new AddTicketReplyTool(), new { ticket = second, body = "I already called them." });
        var sent = JsonElement.Parse(await CallAsync(kit, new SendTicketRepliesTool(), new { previewToken = token }, first, second));
        var again = await CallAsync(kit, new SendTicketRepliesTool(), new { previewToken = token }, first, second);

        // Assert
        Assert.Equal([secondNumber, firstNumber], prepared.GetProperty("replies").EnumerateArray().Select(reply => reply.GetProperty("ticket").GetString()).OrderByDescending(number => number == secondNumber));
        Assert.Equal([second, third], prepared.GetProperty("leftOut").EnumerateArray().Select(left => left.GetProperty("ticket").GetString()));
        Assert.Equal($"Send public replies on 2 tickets. They can't be taken back. • {firstNumber} 'Broken printer', to Lee: A new one is on its way. • {secondNumber} 'Slow laptop', to Lee: Please restart it.", card);
        Assert.Equal((2, 1), (sent.GetProperty("asked").GetInt32(), sent.GetProperty("sent").GetInt32()));
        Assert.Equal((secondNumber, "somebody wrote on it or changed it since the list was shown"), (Assert.Single(sent.GetProperty("leftOut").EnumerateArray()).GetProperty("ticket").GetString(), sent.GetProperty("leftOut")[0].GetProperty("why").GetString()));
        Assert.Equal(TicketStatusCategory.Solved, (await PartAsync(kit, first)).StatusCategory);
        Assert.StartsWith("Nothing was sent: the previewToken is not one prepareTicketReplies issued to you", again, StringComparison.Ordinal);
        Assert.Equal(1, (await kit.EntriesAsync(first)).Count(entry => entry.Kind == TicketsConstants.EntryKinds.Reply && entry.Body.Contains("A new one", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ASearchByDueTime_ListsTheTicketsThatMissATargetThen_SoonestFirst()
    {
        // Arrange (each ticket's first answer is due an hour after it came and its solution after eight; no business hours)
        await using var kit = await CreateAsync(withPolicy: true);
        var late = await OpenAsync(kit, "Late");
        var second = await OpenAsync(kit, "Second");
        var first = await OpenAsync(kit, "First");
        var waiting = await OpenAsync(kit, "Waiting");
        await OpenAsync(kit, "Afternoon");
        await MoveDueAsync(kit, late, _now.AddHours(-1), _now.AddHours(8));
        await MoveDueAsync(kit, second, _now.AddMinutes(40), _now.AddHours(8));

        // Past its first answer already, and the next target it misses is the earliest of them all.
        await MoveDueAsync(kit, first, _now.AddHours(-2), _now.AddMinutes(20));
        await MoveDueAsync(kit, waiting, _now.AddMinutes(30), _now.AddMinutes(50));
        await CallAsync(kit, new UpdateTicketTool(), new { ticket = waiting, statusId = TicketKit.Pending.ItemId });

        // Act (the kit's clock shows local time two hours ahead; "Afternoon" is due at exactly one hour from now)
        var before = Local(_now.AddHours(1));
        var due = await JsonAsync(kit, new SearchTicketsTool(), new { dueBefore = before });
        var secondPage = await JsonAsync(kit, new SearchTicketsTool(), new { dueBefore = before, take = 1, page = 2 });
        var overdue = await JsonAsync(kit, new SearchTicketsTool(), new { overdue = true });
        var both = await JsonAsync(kit, new SearchTicketsTool(), new { dueBefore = before, overdue = true });
        var named = await JsonAsync(kit, new SearchTicketsTool(), new { dueBefore = before, query = "second" });
        var passed = await JsonAsync(kit, new SearchTicketsTool(), new { dueBefore = Local(_now.AddHours(-3)), overdue = true });
        var byPriority = await JsonAsync(kit, new SearchTicketsTool(), new { dueBefore = before, sort = "created", take = 1 });

        // Assert
        Assert.Equal(["First", "Second"], Subjects(due));
        Assert.Equal(2, due.GetProperty("total").GetInt32());
        var target = Assert.Single(due.GetProperty("tickets")[0].GetProperty("targets").EnumerateArray().ToArray());
        Assert.Equal("Resolution", target.GetProperty("metric").GetString());
        Assert.Equal("2026-11-02T14:20:00+02:00", target.GetProperty("due").GetString());
        Assert.True(due.GetProperty("tickets")[0].GetProperty("overdue").GetBoolean());
        Assert.Equal(["Second"], Subjects(secondPage));
        Assert.Equal(["First", "Late"], Subjects(overdue));
        Assert.Equal(["First", "Late", "Second"], Subjects(both));
        Assert.Equal(["Second"], Subjects(named));
        Assert.Equal(["First", "Late"], Subjects(passed));
        Assert.Single(Subjects(byPriority));
        Assert.Equal(2, byPriority.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task ASearchByDueTime_IsNotCrowdedOutByTheTargetsOfOtherTickets()
    {
        // Arrange (more earlier targets than are read at a time, all of tickets the search does not ask for)
        await using var kit = await CreateAsync(withPolicy: true);
        var mine = await OpenAsync(kit, "Mine");
        await MoveDueAsync(kit, mine, _now.AddHours(-1), _now.AddHours(8));
        await kit.RunAsync(async services =>
        {
            var timers = services.GetRequiredService<CrestApps.OrchardCore.ServiceLevels.Core.Services.IServiceLevelTimerStore>();

            for (var i = 0; i <= SearchTicketsTool.TargetsPerRead; i++)
            {
                await timers.CreateAsync(
                    new ServiceLevelTimer
                    {
                        ItemId = $"other-{i}",
                        Subject = DefaultTicketService.SubjectOf($"other-{i}"),
                        Metric = "Resolution",
                        State = ServiceLevelTimerState.Running,
                        DueUtc = _now.AddHours(-5),
                    },
                    TestContext.Current.CancellationToken);
            }

            return true;
        });

        // Act
        var overdue = await JsonAsync(kit, new SearchTicketsTool(), new { overdue = true });

        // Assert
        Assert.Equal(["Mine"], Subjects(overdue));
        Assert.Equal(1, overdue.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task ASearch_FindsTheWordsOfTheSubjectInAnyOrder_AndTheRequesterByEmail()
    {
        // Arrange
        await using var kit = await CreateAsync();
        await OpenAsync(kit, "Chair wheels do not roll", "Lee@Example.com");
        await OpenAsync(kit, "Chair arm is loose");

        // Act & Assert
        Assert.Equal(["Chair wheels do not roll"], Subjects(await JsonAsync(kit, new SearchTicketsTool(), new { query = "wheels  chair" })));
        Assert.Equal(2, Subjects(await JsonAsync(kit, new SearchTicketsTool(), new { query = "chair printer" })).Length);
        Assert.Empty(Subjects(await JsonAsync(kit, new SearchTicketsTool(), new { query = "desk printer" })));
        Assert.Equal(["Chair wheels do not roll"], Subjects(await JsonAsync(kit, new SearchTicketsTool(), new { requester = "lee@example.com" })));
        Assert.Empty(Subjects(await JsonAsync(kit, new SearchTicketsTool(), new { requester = "ana@example.com" })));
    }

    [Fact]
    public async Task APlan_IsSetAndClearedValueByValue_AndAnEmptyTextChangesNothing()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var id = await OpenAsync(kit, "Printer jams");

        // Act
        var set = await JsonAsync(kit, new UpdateTicketTool(), new { ticket = id, impact = "High", urgency = "low", billingType = "Billable", estimatedStart = "2026-11-03T09:00", estimatedMinutes = 90, assigneeId = "ben", teamId = "tier-1" });
        var planned = await PartAsync(kit, id);
        await CallAsync(kit, new UpdateTicketTool(), new { ticket = id, clear = new[] { "impact", "estimatedMinutes" }, estimatedMinutes = 0 });
        var cleared = await PartAsync(kit, id);
        await CallAsync(kit, new UpdateTicketTool(), new { ticket = id, clear = "estimatedStart, assigneeId", teamId = (string)null });
        var unassigned = await PartAsync(kit, id);

        // A model sends an empty text for the arguments it does not use.
        await CallAsync(kit, new UpdateTicketTool(), new { ticket = id, priorityId = TicketKit.Urgent.ItemId, teamId = "", assigneeId = "", categoryId = "", urgency = "", billingType = "", estimatedMinutes = 0, clear = Array.Empty<string>() });
        var raised = await PartAsync(kit, id);

        // Assert
        Assert.Equal("2026-11-03T09:00:00+02:00", set.GetProperty("estimatedStart").GetString());
        Assert.Equal((TicketLevel.High, TicketLevel.Low, TicketBillingType.Billable), (planned.Impact, planned.Urgency, planned.BillingType));
        Assert.Equal(new DateTime(2026, 11, 3, 7, 0, 0, DateTimeKind.Utc), planned.EstimatedStartUtc);
        Assert.Equal(90, planned.EstimatedMinutes);
        Assert.Equal(("ben", "tier-1"), (planned.AssigneeId, planned.TeamId));
        Assert.Equal((null, TicketLevel.Low, TicketBillingType.Billable), (cleared.Impact, cleared.Urgency, cleared.BillingType));
        Assert.Null(cleared.EstimatedMinutes);
        Assert.Equal(planned.EstimatedStartUtc, cleared.EstimatedStartUtc);
        Assert.Null(unassigned.EstimatedStartUtc);
        Assert.Null(unassigned.AssigneeId);
        Assert.Equal("tier-1", unassigned.TeamId);
        Assert.Equal(TicketLevel.Low, unassigned.Urgency);
        Assert.Equal(TicketKit.Urgent.ItemId, raised.PriorityId);
        Assert.Equal(("tier-1", TicketLevel.Low, TicketBillingType.Billable), (raised.TeamId, raised.Urgency, raised.BillingType));
    }

    [Theory]
    [InlineData("""{"impact":"Huge"}""")]
    [InlineData("""{"billingType":"Free"}""")]
    [InlineData("""{"estimatedStart":"tomorrow"}""")]
    [InlineData("""{"estimatedMinutes":-5}""")]
    [InlineData("""{"estimatedMinutes":0}""")]
    [InlineData("""{"desk":"support","priorityId":"urgent"}""")]
    [InlineData("""{"clear":["statusId"]}""")]
    [InlineData("""{"clear":["teamId"],"teamId":"tier-1"}""")]
    [InlineData("""{"assigneeId":""}""")]
    [InlineData("""{}""")]
    public async Task AChangeThatCannotBeRead_ChangesNothing(string json)
    {
        // Arrange
        await using var kit = await CreateAsync();
        var id = await OpenAsync(kit, "Printer jams");
        var arguments = JsonSerializer.Deserialize<Dictionary<string, object>>(json);
        arguments["ticket"] = id;
        var before = (await kit.EntriesAsync(id)).Count;

        // Act
        var answer = await CallAsync(kit, new UpdateTicketTool(), arguments);

        // Assert
        Assert.StartsWith("Nothing changed", answer, StringComparison.Ordinal);
        Assert.Equal(before, (await kit.EntriesAsync(id)).Count);
        Assert.Equal(TicketKit.Normal.ItemId, (await PartAsync(kit, id)).PriorityId ?? TicketKit.Normal.ItemId);
    }

    [Fact]
    public async Task AMerge_ClosesOneTicket_KeepsItsReplies_AndBringsItsPeople()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var older = await OpenAsync(kit, "Chair wheels stick", requester: new PartyRef(PartyKinds.Contact, "milo"));
        var newer = await OpenAsync(kit, "Chair wheels do not roll", requester: new PartyRef(PartyKinds.Contact, "odette"));
        await CallAsync(kit, new AddTicketReplyTool(), new { ticket = newer, body = "We are looking into it." });
        var number = (await PartAsync(kit, older)).Number;
        var repliesBefore = (await kit.EntriesAsync(newer)).Count(entry => entry.Kind == TicketsConstants.EntryKinds.Reply);

        // Act
        var merged = await JsonAsync(kit, new MergeTicketsTool(), new { ticket = newer, intoTicket = number });
        var again = await CallAsync(kit, new MergeTicketsTool(), new { ticket = newer, intoTicket = number });
        var itself = await CallAsync(kit, new MergeTicketsTool(), new { ticket = older, intoTicket = number });

        // Assert
        var (kept, gone) = (await PartAsync(kit, older), await PartAsync(kit, newer));
        Assert.Equal(older, merged.GetProperty("into").GetProperty("id").GetString());
        Assert.Equal(older, gone.MergedIntoId);
        Assert.Equal(TicketStatusCategory.Closed, gone.StatusCategory);
        Assert.NotEqual(TicketStatusCategory.Closed, kept.StatusCategory);
        Assert.Equal("milo", kept.Requester.Id);
        Assert.Contains(new PartyRef(PartyKinds.Contact, "odette"), kept.Participants);
        Assert.Equal(repliesBefore, (await kit.EntriesAsync(newer)).Count(entry => entry.Kind == TicketsConstants.EntryKinds.Reply));
        Assert.StartsWith("Nothing was merged", again, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was merged", itself, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALink_IsMadeByTicketNumber_ChangedAndRemoved()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var problem = await OpenAsync(kit, "Mail is down");
        var id = await OpenAsync(kit, "I get no mail");
        var record = "ticket:" + (await PartAsync(kit, problem)).Number;

        // Act
        await CallAsync(kit, new LinkTicketTool(), new { ticket = id, record });
        var related = Assert.Single((await PartAsync(kit, id)).Links);
        await CallAsync(kit, new LinkTicketTool(), new { ticket = id, record, relation = "problem" });
        var changed = Assert.Single((await PartAsync(kit, id)).Links);
        var unknown = await CallAsync(kit, new LinkTicketTool(), new { ticket = id, record, relation = "Cousin" });
        var misspelled = await CallAsync(kit, new LinkTicketTool(), new { ticket = id, record, kind = "Duplicate" });
        await CallAsync(kit, new LinkTicketTool(), new { ticket = id, record, remove = true });

        // Assert
        Assert.Equal((TicketsConstants.RecordKind, problem, TicketLinkKinds.Related), (related.Record.Kind, related.Record.Id, related.Kind));
        Assert.Equal(TicketLinkKinds.Problem, changed.Kind);
        Assert.StartsWith("Nothing changed", unknown, StringComparison.Ordinal);
        Assert.StartsWith("Nothing changed: 'kind'", misspelled, StringComparison.Ordinal);
        Assert.Empty((await PartAsync(kit, id)).Links);
    }

    [Fact]
    public async Task AnApproval_IsReadAndDecidedByItsApprover_WhoMustSayWhyTheyRefuse()
    {
        // Arrange
        await using var kit = await CreateAsync(userId: "mia");
        var id = await OpenAsync(kit, "New laptop");
        await kit.RunAsync(services => services.GetRequiredService<ITicketService>().StartApprovalAsync(
            id,
            [new TicketApprovalStep { Name = "Manager", ApproverIds = ["mia"] }, new TicketApprovalStep { Name = "Finance", ApproverIds = ["fay"] }],
            null,
            TicketActor.Site,
            TestContext.Current.CancellationToken));

        // Act
        var waiting = await JsonAsync(kit, new GetTicketApprovalTool(), new { ticket = id });
        var silent = await CallAsync(kit, new DecideTicketApprovalTool(), new { ticket = id, approve = false });
        var unread = await CallAsync(kit, new DecideTicketApprovalTool(), new { ticket = id, approve = "perhaps" });
        var untouched = (await PartAsync(kit, id)).Approval;
        var decided = await JsonAsync(kit, new DecideTicketApprovalTool(), new { ticket = id, approve = true });
        var notTheirs = await CallAsync(kit, new DecideTicketApprovalTool(), new { ticket = id, approve = true });

        // Assert
        Assert.Equal("It is broken.", waiting.GetProperty("request").GetString());
        Assert.True(waiting.GetProperty("waitsForYou").GetBoolean());
        Assert.StartsWith("Nothing was decided", silent, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was decided", unread, StringComparison.Ordinal);
        Assert.Equal(0, untouched.CurrentStep);
        Assert.Equal("Finance", decided.GetProperty("waitingStep").GetString());
        Assert.False(decided.GetProperty("waitsForYou").GetBoolean());
        Assert.StartsWith("Nothing was decided", notTheirs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoggedTime_IsTheSignedInUsers_AndAClosedTicketTakesNone()
    {
        // Arrange
        TimeEntry logged = null;
        var tracker = new Mock<ITimeTrackerService>();
        tracker.Setup(value => value.InsertAsync(It.IsAny<TimeEntry>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((TimeEntry entry, string _, string _, CancellationToken _) => logged = entry)
            .ReturnsAsync((TimeEntry entry, string _, string _, CancellationToken _) => new TimeTrackerResult { Entry = entry });
        tracker.Setup(value => value.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => logged is null ? [] : [logged]);
        await using var kit = await CreateAsync(
            userId: "ana",
            configureDesk: desk => desk.Put(new TicketDeskTimeSettings { StageId = "tickets", NotBilledStageId = "free" }),
            configureServices: services => services
                .AddSingleton(tracker.Object)
                .AddSingleton(RecipeRoundTrip.Localizer<TicketTime>())
                .AddScoped<TicketTime>());
        var id = await OpenAsync(kit, "Printer jams");

        // Act
        var unread = await CallAsync(kit, new LogTicketTimeTool(), new { ticket = id, minutes = "half an hour" });
        var misspelled = await CallAsync(kit, new LogTicketTimeTool(), new { ticket = id, minutes = 45, notes = "Cleaned the rollers" });
        var answer = await JsonAsync(kit, new LogTicketTimeTool(), new { ticket = id, minutes = 45, started = "2026-11-02T10:00", note = "Cleaned the rollers", billable = false });
        await CallAsync(kit, new UpdateTicketTool(), new { ticket = id, statusId = TicketKit.Solved.ItemId });
        await CallAsync(kit, new UpdateTicketTool(), new { ticket = id, statusId = TicketKit.Closed.ItemId });
        var closed = await CallAsync(kit, new LogTicketTimeTool(), new { ticket = id, minutes = 45 });

        // Assert
        Assert.StartsWith("Nothing was logged", unread, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was logged: 'notes'", misspelled, StringComparison.Ordinal);
        Assert.Equal(("ana", "free", "Cleaned the rollers"), (logged.UserId, logged.StageId, logged.Note));
        Assert.Equal(new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc), logged.StartUtc);
        Assert.Equal(45, answer.GetProperty("ticketTotalMinutes").GetInt32());
        Assert.Equal("2026-11-02T10:00:00+02:00", answer.GetProperty("started").GetString());
        Assert.Equal("Nothing was logged: the ticket is closed.", closed);
    }

    private static Task<TicketKit> CreateAsync(bool withPolicy = false, string userId = null, Action<TicketDesk> configureDesk = null, Action<IServiceCollection> configureServices = null)
        => TicketKit.CreateAsync(withPolicy, configureDesk, services =>
        {
            services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => _now, TimeSpan.FromHours(2)));

            // A mock: what the real one holds is lost when the method that sets it returns.
            var context = userId is null ? null : new DefaultHttpContext { User = CalendarTestHarness.User(userId) };
            services.AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == context));
            configureServices?.Invoke(services);
        });

    private static async Task<string> OpenAsync(TicketKit kit, string subject, string email = null, PartyRef requester = default)
    {
        var result = await kit.RunAsync(services => services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Subject = subject,
            Body = "It is broken.",
            DeskId = "support",
            Requester = requester,
            RequesterContact = email is null ? null : new ContactInfo { Name = "Lee", Email = email },
            Channel = TicketsConstants.Channels.Agent,
        }, TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return result.Ticket.ContentItemId;
    }

    private static Task<bool> MoveDueAsync(TicketKit kit, string ticketId, DateTime firstResponse, DateTime resolution)
        => kit.RunAsync(async services =>
        {
            var timers = services.GetRequiredService<CrestApps.OrchardCore.ServiceLevels.Core.Services.IServiceLevelTimerStore>();

            foreach (var timer in await services.GetRequiredService<IServiceLevelTracker>().GetTimersAsync(DefaultTicketService.SubjectOf(ticketId), activeOnly: true, TestContext.Current.CancellationToken))
            {
                timer.DueUtc = timer.Metric == "FirstResponse" ? firstResponse : resolution;
                await timers.UpdateAsync(timer, TestContext.Current.CancellationToken);
            }

            var ticket = await services.GetRequiredService<ITicketService>().GetAsync(ticketId);
            ticket.Alter<TicketPart>(part => part.NextDueUtc = firstResponse < resolution ? firstResponse : resolution);
            await services.GetRequiredService<IContentManager>().UpdateAsync(ticket);

            return true;
        });

    private static async Task<TicketPart> PartAsync(TicketKit kit, string ticketId)
        => (await kit.GetAsync(ticketId)).GetOrCreate<TicketPart>();

    private static async Task<JsonElement> JsonAsync(TicketKit kit, AIFunction tool, object arguments)
    {
        var answer = await CallAsync(kit, tool, arguments);

        Assert.StartsWith("{", answer, StringComparison.Ordinal);

        return JsonElement.Parse(answer);
    }

    // The arguments as a model sends them: JSON values.
    private static Task<string> CallAsync(TicketKit kit, AIFunction tool, object arguments)
        => kit.RunAsync(async services =>
        {
            var values = JsonSerializer.SerializeToElement(arguments).EnumerateObject().ToDictionary(value => value.Name, value => (object)value.Value);

            return (await tool.InvokeAsync(new AIFunctionArguments(values) { Services = services }, TestContext.Current.CancellationToken))?.ToString();
        });

    // As the rule hands the tool the tickets of a list the user may reply on.
    private static Task<string> CallAsync(TicketKit kit, AIFunction tool, object arguments, params string[] tickets)
        => kit.RunAsync(async services =>
        {
            var values = JsonSerializer.SerializeToElement(arguments).EnumerateObject().ToDictionary(value => value.Name, value => (object)value.Value);
            var call = new AIFunctionArguments(values) { Services = services };
            var targets = new Dictionary<string, ContentItem>();

            foreach (var key in tickets)
            {
                targets[key] = await TicketAITool.FindAsync(services.GetRequiredService<ITicketService>(), key);
            }

            call.SetAuthorizedRecord(new TicketReplyTargets(targets));

            return (await tool.InvokeAsync(call, TestContext.Current.CancellationToken))?.ToString();
        });

    private static string Local(DateTime utc)
        => utc.AddHours(2).ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture);

    private static string[] Subjects(JsonElement answer)
        => [.. answer.GetProperty("tickets").EnumerateArray().Select(ticket => ticket.GetProperty("subject").GetString())];
}
