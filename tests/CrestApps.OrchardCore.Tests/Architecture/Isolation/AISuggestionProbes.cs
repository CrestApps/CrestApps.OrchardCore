using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Tickets;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI.Suggestions;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Portal;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Architecture.Isolation;

/// <summary>
/// The AI suggestions asked from a record's page (WP15-T04), which check access, as the AI tools do through their access
/// rule. Each user asks for a suggestion on every ticket of both accounts, and the probe
/// lists the tickets a suggestion was made for and every record the model was given. A source search that returns the
/// records of both accounts stands in for the tenant, so only the production filters (the ticket access service and the
/// suggestion composer) keep the other account's records out.
/// </summary>
internal sealed class AISuggestionTicketProbe : IIsolationProbe
{
    private readonly string _kind;

    public AISuggestionTicketProbe(string kind)
    {
        _kind = kind;
    }

    public string Name => "AI suggestions: " + _kind;

    public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
    {
        var session = services.GetRequiredService<ISession>();
        var tickets = await session.Query<ContentItem, TicketIndex>().ListAsync(TestContext.Current.CancellationToken);
        var byId = tickets.ToDictionary(ticket => ticket.ContentItemId, StringComparer.Ordinal);

        var ticketService = new Mock<ITicketService>();
        ticketService.Setup(value => value.GetAsync(It.IsAny<string>())).ReturnsAsync((string id) => byId.GetValueOrDefault(id ?? string.Empty));

        var timeline = new Mock<ITimelineService>();
        timeline.Setup(value => value.ListAsync(It.IsAny<TimelineQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimelineQuery query, CancellationToken _) => new TimelinePage(
                [new TimelineEntry { Subject = query.Subject, Kind = TicketsConstants.EntryKinds.Reply, Body = "Help with " + query.Subject.Id, CreatedUtc = CalendarTestHarness.Now }],
                1));

        var desks = IsolationProbesDesks.Create();
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var access = new DefaultTicketAccessService(authorization, desks, services);

        // Every desk has an AI assistant here: only the access rules keep a ticket from the model.
        var modelProvider = new Mock<ITicketAIModelProvider>();
        modelProvider.Setup(value => value.FindAsync(It.IsAny<ContentItem>(), It.IsAny<CancellationToken>())).ReturnsAsync(Mock.Of<IAISuggestionModel>());
        var models = modelProvider.Object;
        var reader = new TicketAIReader(ticketService.Object, access, timeline.Object, models, portal: services.GetService<TicketPortalAccess>());
        var recorder = new RecordingSuggestions(byId.Keys);
        var sources = new ITicketAISourceProvider[] { new EveryTicketSource(tickets) };
        var principal = Agent(user);

        IAISuggestionKind kind = _kind switch
        {
            TicketSummaryKind.KindName => new TicketSummaryKind(reader, recorder, new PassThrough<TicketSummaryKind>()),
            TicketResolutionKind.KindName => new TicketResolutionKind(reader, sources, recorder, new PassThrough<TicketResolutionKind>()),
            TicketDraftReplyKind.KindName => new TicketDraftReplyKind(reader, sources, recorder, new PassThrough<TicketDraftReplyKind>()),
            global::CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions.KnowledgeArticleFromTicketKind.KindName => ArticleKind(ticketService.Object, access, timeline.Object, recorder, models),
            _ => new TicketTriageKind(
                reader,
                ticketService.Object,
                NoCategories(),
                Empty<TicketPriority>(),
                desks,
                authorization,
                recorder,
                FakeTicketAssistant.Create(desks, Empty<TicketPriority>(), timeline.Object, ticketService.Object, _ => "{}", []),
                new PassThrough<TicketTriageKind>(),
                timeline: timeline.Object),
        };

        foreach (var ticket in tickets)
        {
            // An article is written from a solved ticket.
            ticket.Alter<TicketPart>(part => part.StatusCategory = TicketStatusCategory.Solved);
            await kind.SuggestAsync(new AISuggestionContext { SubjectId = ticket.ContentItemId, User = principal }, TestContext.Current.CancellationToken);
        }

        return [.. recorder.Seen.Distinct(StringComparer.Ordinal)];
    }

    // A member of staff works their own desk fully (view, change, reply, note); a portal user stays as they are.
    private static ClaimsPrincipal Agent(IsolationUser user)
    {
        if (user.Kind != IsolationUserKind.Staff)
        {
            return user.Principal;
        }

        var desk = IsolationWorld.DeskOf(user.Side);

        return CalendarTestHarness.User(
            user.UserId,
            TicketsPermissions.ForDesk(TicketOperation.ViewAll, desk).Name,
            TicketsPermissions.ForDesk(TicketOperation.Edit, desk).Name,
            TicketsPermissions.ForDesk(TicketOperation.Reply, desk).Name,
            TicketsPermissions.ForDesk(TicketOperation.Note, desk).Name);
    }

    // Article from a ticket (WP15-T04g): anyone may write articles here, so only the ticket access service decides.
    private static global::CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions.KnowledgeArticleFromTicketKind ArticleKind(ITicketService tickets, ITicketAccessService access, ITimelineService timeline, IAISuggestionService suggestions, ITicketAIModelProvider models)
    {
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(value => value.NewAsync(It.IsAny<string>())).ReturnsAsync((string type) => new ContentItem { ContentType = type });

        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return new global::CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions.KnowledgeArticleFromTicketKind(
            tickets,
            access,
            timeline,
            contentManager.Object,
            authorization.Object,
            suggestions,
            models,
            new PassThrough<global::CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions.KnowledgeArticleFromTicketKind>());
    }

    private static ITicketCategoryService NoCategories()
    {
        var categories = new Mock<ITicketCategoryService>();
        categories.Setup(value => value.ListAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        return categories.Object;
    }

    private static CrestApps.Core.Services.ICatalog<T> Empty<T>()
        where T : CrestApps.Core.Models.CatalogItem
    {
        var catalog = new Mock<CrestApps.Core.Services.ICatalog<T>>();
        catalog.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<T>>([]));

        return catalog.Object;
    }

    /// <summary>
    /// Every ticket of both accounts as a solved ticket the model could read, whoever asks.
    /// </summary>
    private sealed class EveryTicketSource : ITicketAISourceProvider
    {
        private readonly IEnumerable<ContentItem> _tickets;

        public EveryTicketSource(IEnumerable<ContentItem> tickets)
        {
            _tickets = tickets;
        }

        public Task<IReadOnlyList<TicketAISource>> FindAsync(TicketAISourceQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<TicketAISource>>([.. _tickets
                .Where(ticket => ticket.ContentItemId != query.Ticket.ContentItemId)
                .Select(ticket => new TicketAISource
                {
                    Record = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
                    Id = ticket.ContentItemId,
                    Kind = "SolvedTicket",
                    AccountId = ticket.GetOrCreate<TicketPart>().AccountId,
                    Visibility = TicketAISourceVisibility.Account,
                    Title = ticket.ContentItemId,
                    Text = "Fixed " + ticket.ContentItemId,
                })]);
    }

    /// <summary>
    /// Records what each suggestion was made for and every ticket its model input names.
    /// </summary>
    internal sealed class RecordingSuggestions : IAISuggestionService
    {
        private readonly IReadOnlyCollection<string> _ids;

        public RecordingSuggestions(IEnumerable<string> ids)
        {
            _ids = [.. ids];
        }

        public List<string> Seen { get; } = [];

        public List<string> Sources { get; } = [];

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<AISuggestionResult> SuggestAsync(AISuggestionRequest request, CancellationToken cancellationToken = default)
        {
            Seen.Add(request.Subject.Id);
            Seen.AddRange(request.Sources.Select(source => source.Id));
            Sources.AddRange(request.Sources.Select(source => source.Id));
            Seen.AddRange(_ids.Where(id => request.Input?.Contains(id, StringComparison.Ordinal) == true));

            return Task.FromResult(new AISuggestionResult
            {
                Suggestion = new AISuggestion { ItemId = "suggestion", Kind = request.Kind, Subject = request.Subject, UserId = request.UserId, Status = AISuggestionStatus.Pending },
            });
        }

        public Task<AISuggestion> FindAsync(string suggestionId, CancellationToken cancellationToken = default)
            => Task.FromResult<AISuggestion>(null);

        public Task<AISuggestionResult> DecideAsync(string suggestionId, AISuggestionDecision decision, CancellationToken cancellationToken = default)
            => Task.FromResult(AISuggestionResult.Fail("Not used."));
    }

    internal sealed class PassThrough<T> : Microsoft.Extensions.Localization.IStringLocalizer<T>
    {
        public Microsoft.Extensions.Localization.LocalizedString this[string name]
            => new(name, name);

        public Microsoft.Extensions.Localization.LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<Microsoft.Extensions.Localization.LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}

/// <summary>
/// Time entry suggestions (WP15-T04e): every person asks for their day; the activity source returns the work of both
/// sides' staff, so only the production filter keeps another person's records out.
/// </summary>
internal sealed class AISuggestionTimeProbe : IIsolationProbe
{
    public string Name => "AI suggestions: time entries";

    public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
    {
        var day = DateOnly.FromDateTime(CalendarTestHarness.Now);
        var activity = new List<global::CrestApps.OrchardCore.TimeTracker.Services.TimeActivity>();

        foreach (var side in new[] { IsolationWorld.SideA, IsolationWorld.SideB })
        {
            var letter = side.ToLowerInvariant();

            foreach (var number in new[] { 1, 2, 3 })
            {
                activity.Add(new("staff-" + letter, "TicketReply", new RecordRef(TicketsConstants.RecordKind, $"ticket-{letter}{number}"), CalendarTestHarness.Now.AddHours(-number), null, "Reply"));
            }
        }

        var source = new Mock<global::CrestApps.OrchardCore.TimeTracker.Services.ITimeActivitySource>();
        source.Setup(value => value.ListAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(activity);

        var tracker = new Mock<global::CrestApps.OrchardCore.TimeTracker.Services.ITimeTrackerService>();
        tracker.Setup(value => value.ListAsync(It.IsAny<global::CrestApps.OrchardCore.TimeTracker.Models.TimeEntryQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var stages = new Mock<global::CrestApps.OrchardCore.TimeTracker.Services.ITimeStageManager>();
        stages.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IEnumerable<global::CrestApps.OrchardCore.TimeTracker.Models.TimeStage>>([]));

        var zone = new Mock<global::OrchardCore.Modules.ITimeZone>();
        zone.Setup(value => value.TimeZoneId).Returns("UTC");
        var localClock = new Mock<global::OrchardCore.Modules.ILocalClock>();
        localClock.Setup(value => value.GetLocalTimeZoneAsync()).ReturnsAsync(zone.Object);

        var recorder = new AISuggestionTicketProbe.RecordingSuggestions([]);
        var kind = new global::CrestApps.OrchardCore.TimeTracker.AI.Suggestions.TimeEntrySuggestionKind(
            [source.Object],
            [],
            tracker.Object,
            stages.Object,
            services.GetRequiredService<IAuthorizationService>(),
            recorder,
            localClock.Object,
            services.GetRequiredService<global::OrchardCore.Modules.IClock>(),
            Microsoft.Extensions.Options.Options.Create(new global::CrestApps.OrchardCore.TimeTracker.Models.TimeEntryRecordSourceOptions()),
            [],
            [],
            new AISuggestionTicketProbe.PassThrough<global::CrestApps.OrchardCore.TimeTracker.AI.Suggestions.TimeEntrySuggestionKind>());

        // A member of staff tracks their own time; a portal user doesn't.
        var principal = user.Kind == IsolationUserKind.Staff
            ? CalendarTestHarness.User(user.UserId, global::CrestApps.OrchardCore.TimeTracker.TimeTrackerPermissions.TrackOwnTime.Name)
            : user.Principal;

        await kind.SuggestAsync(new AISuggestionContext { SubjectId = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), User = principal }, TestContext.Current.CancellationToken);

        // The day itself is no account's record: only the records the work was on count.
        return [.. recorder.Sources.Distinct(StringComparer.Ordinal)];
    }
}

/// <summary>
/// Receipt extraction (WP15-T04f): each side's staff user has an expense report; every user asks to read a receipt into
/// each report, and only the production access service decides which they may.
/// </summary>
internal sealed class AISuggestionReceiptProbe : IIsolationProbe
{
    public string Name => "AI suggestions: receipt extraction";

    public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
    {
        var reports = new[] { IsolationWorld.SideA, IsolationWorld.SideB }
            .Select(side =>
            {
                var id = "expense-report-" + side.ToLowerInvariant();
                world.Claim(id, side);

                return new global::CrestApps.OrchardCore.Expenses.Models.ExpenseReport { ItemId = id, UserId = "staff-" + side.ToLowerInvariant(), Currency = "USD" };
            })
            .ToList();

        var reportService = new Mock<global::CrestApps.OrchardCore.Expenses.Services.IExpenseReportService>();
        reportService.Setup(value => value.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string id, CancellationToken _) => reports.FirstOrDefault(report => report.ItemId == id));

        var authorization = services.GetRequiredService<IAuthorizationService>();
        var recorder = new AISuggestionTicketProbe.RecordingSuggestions([]);
        var kind = new global::CrestApps.OrchardCore.Expenses.AI.Suggestions.ReceiptExtractionKind(
            reportService.Object,
            new global::CrestApps.OrchardCore.Expenses.Core.Services.DefaultExpenseAccessService(authorization),
            recorder,
            new AISuggestionTicketProbe.PassThrough<global::CrestApps.OrchardCore.Expenses.AI.Suggestions.ReceiptExtractionKind>());

        // Staff submit their own expenses; portal users don't.
        var principal = user.Kind == IsolationUserKind.Staff
            ? CalendarTestHarness.User(user.UserId, global::CrestApps.OrchardCore.Expenses.ExpensesPermissions.SubmitExpenses.Name)
            : user.Principal;

        foreach (var report in reports)
        {
            var context = new AISuggestionContext { SubjectId = report.ItemId, User = principal };
            context.Values["input"] = "SHOP / Total 10.00 USD";

            await kind.SuggestAsync(context, TestContext.Current.CancellationToken);
        }

        return [.. recorder.Seen.Distinct(StringComparer.Ordinal)];
    }
}

/// <summary>
/// Project plan draft (WP15-T04h). Estimates have no account scope in Invoicing (managing estimates is a tenant-wide
/// right), so a member of staff here manages estimates and projects and asks for a plan from their own side's
/// estimate while the other side's sits in the same catalog: what the model reads must hold nothing of the other
/// side. A portal user asks for both and gets nothing.
/// </summary>
internal sealed class AISuggestionProjectPlanProbe : IIsolationProbe
{
    public string Name => "AI suggestions: project plan";

    public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
    {
        var estimates = new[] { IsolationWorld.SideA, IsolationWorld.SideB }
            .Select(side =>
            {
                var id = "estimate-" + side.ToLowerInvariant();
                world.Claim(id, side);

                return new global::CrestApps.OrchardCore.Invoicing.Models.Estimate { ItemId = id, Number = id, Notes = "Work for " + id };
            })
            .ToList();

        var catalog = new Mock<global::CrestApps.Core.Services.ICatalog<global::CrestApps.OrchardCore.Invoicing.Models.Estimate>>();
        catalog.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(estimates.FirstOrDefault(estimate => estimate.ItemId == id)));

        var roles = new Mock<global::CrestApps.Core.Services.ICatalog<global::CrestApps.OrchardCore.Rates.Models.WorkRole>>();
        roles.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<global::CrestApps.OrchardCore.Rates.Models.WorkRole>>([]));

        var recorder = new AISuggestionTicketProbe.RecordingSuggestions(estimates.Select(estimate => estimate.ItemId));
        var kind = new global::CrestApps.OrchardCore.Projects.AI.Suggestions.ProjectPlanDraftKind(
            catalog.Object,
            roles.Object,
            services.GetRequiredService<IAuthorizationService>(),
            recorder,
            Mock.Of<global::OrchardCore.Modules.ILocalClock>(),
            new AISuggestionTicketProbe.PassThrough<global::CrestApps.OrchardCore.Projects.AI.Suggestions.ProjectPlanDraftKind>());

        var principal = user.Kind == IsolationUserKind.Staff
            ? CalendarTestHarness.User(user.UserId, global::CrestApps.OrchardCore.Invoicing.Core.InvoicingPermissions.ManageEstimates.Name, global::CrestApps.OrchardCore.Projects.ProjectsPermissions.ManageProjects.Name)
            : user.Principal;
        var asked = user.Kind == IsolationUserKind.Staff
            ? estimates.Where(estimate => estimate.ItemId == "estimate-" + user.Side.ToLowerInvariant())
            : estimates;

        foreach (var estimate in asked)
        {
            await kind.SuggestAsync(new AISuggestionContext { SubjectId = estimate.ItemId, User = principal }, TestContext.Current.CancellationToken);
        }

        return [.. recorder.Seen.Distinct(StringComparer.Ordinal)];
    }
}

/// <summary>
/// The two desks of the isolation world.
/// </summary>
internal static class IsolationProbesDesks
{
    public static CrestApps.Core.Services.ICatalog<TicketDesk> Create()
    {
        var desks = new Mock<CrestApps.Core.Services.ICatalog<TicketDesk>>();

        desks.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<TicketDesk>>([IsolationWorld.DeskA, IsolationWorld.DeskB]));
        desks.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id == IsolationWorld.DeskA.ItemId ? IsolationWorld.DeskA : id == IsolationWorld.DeskB.ItemId ? IsolationWorld.DeskB : null));

        return desks.Object;
    }
}
