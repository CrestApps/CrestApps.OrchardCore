using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Tests.Approvals;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Changes.Approvals;
using CrestApps.OrchardCore.Tickets.Changes.Drivers;
using CrestApps.OrchardCore.Tickets.Changes.Handlers;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Changes.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Changes, templates and approval policies held in memory, saved through the change part's handler as the content manager
/// saves them. <see cref="SignIn"/> starts another person's request.
/// </summary>
internal sealed class ChangeHarness
{
    private readonly IClock _clock;
    private readonly ISiteService _siteService;
    private readonly IContentManager _contentManager;

    public ChangeHarness()
    {
        Statuses.Entries.AddRange(
        [
            new TicketStatus { ItemId = "s-new", Name = "New", Category = TicketStatusCategory.New },
            new TicketStatus { ItemId = "s-open", Name = "Open", Category = TicketStatusCategory.Open },
            new TicketStatus { ItemId = "s-hold", Name = "On hold", Category = TicketStatusCategory.OnHold },
            new TicketStatus { ItemId = "s-solved", Name = "Solved", Category = TicketStatusCategory.Solved },
            new TicketStatus { ItemId = "s-closed", Name = "Closed", Category = TicketStatusCategory.Closed },
        ]);
        Tickets = new FakeChangeTicketService(Statuses);

        Mock.Get(Approvals.PolicyManager)
            .Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Approvals.Policies.ToArray());

        var site = new SiteSettings();
        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var clock = new Mock<IClock>();

        clock.SetupGet(entry => entry.UtcNow).Returns(new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc));

        var access = new Mock<ITicketAccessService>();

        access.Setup(service => service.CanAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<ContentItem>(), It.IsAny<TicketOperation>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var contentManager = new Mock<IContentManager>();

        contentManager.Setup(manager => manager.NewAsync(It.IsAny<string>()))
            .ReturnsAsync((string type) => new ContentItem { ContentItemId = "new-" + (Tickets.Items.Count + 1), ContentType = type });

        _clock = clock.Object;
        _siteService = siteService.Object;
        _contentManager = contentManager.Object;
        SignIn("riley");

        var services = new ServiceCollection();

        services.AddSingleton<ITicketService>(Tickets);
        services.AddSingleton(access.Object);
        services.AddTransient(_ => Changes);

        var provider = services.BuildServiceProvider();

        Approvals.Types.Others[TicketsCmdbConstants.Changes.ApprovalType] = new ChangeApprovalTypeHandler(
            new Lazy<ChangeService>(provider.GetRequiredService<ChangeService>),
            new Lazy<ITicketAccessService>(provider.GetRequiredService<ITicketAccessService>),
            new Lazy<ITicketService>(provider.GetRequiredService<ITicketService>),
            Options.Create(new AdminOptions()),
            RecipeRoundTrip.Localizer<ChangeApprovalTypeHandler>());
    }

    public ApprovalsTestContext Approvals { get; } = new();

    public InMemoryCatalog<TicketStatus> Statuses { get; } = new();

    public FakeChangeTicketService Tickets { get; }

    public ChangeService Changes { get; private set; }

    public RecordingNotifier Notifier { get; private set; }

    /// <summary>
    /// Gets who is signed in, by name.
    /// </summary>
    public string UserName { get; private set; }

    /// <summary>
    /// Starts a request of a person, or of the site itself when the name is <see langword="null"/>: the services that live
    /// as long as a request are made anew.
    /// </summary>
    public ChangeHarness SignIn(string userName)
    {
        var plans = new ChangePlanTracker();

        UserName = userName;
        Notifier = new RecordingNotifier();
        Tickets.Handler = new ChangePartHandler(plans, RequestOf(userName), StoredTickets());
        Changes = new ChangeService(
            Tickets,
            Statuses,
            Approvals.Service,
            Approvals.Manager,
            plans,
            _siteService,
            _contentManager,
            [],
            _clock,
            NullLogger<ChangeService>.Instance,
            RecipeRoundTrip.Localizer<ChangeService>());

        return this;
    }

    /// <summary>
    /// Posts the change's editor as it shows the change, with what the person changes in it, and saves the change unless
    /// the editor refuses the post.
    /// </summary>
    /// <returns>The editor's errors.</returns>
    public async Task<IReadOnlyList<string>> PostAsync(string id, Action<ChangePartEditViewModel> change, params Permission[] grants)
    {
        var part = Part(id);
        var posted = new ChangePartEditViewModel
        {
            Type = part.Type,
            Impact = part.Impact,
            Reason = part.Reason,
            ImplementationPlan = part.ImplementationPlan,
            BackoutPlan = part.BackoutPlan,
            TestPlan = part.TestPlan,
            PlannedStart = part.PlannedStartUtc,
            PlannedEnd = part.PlannedEndUtc,
            IsTemplate = part.IsTemplate,
            Answers = new Dictionary<string, string>(part.RiskAnswers),
        };

        change(posted);

        var context = PartContext(posted);
        var saved = await Tickets.EditAsync(id, async item =>
        {
            var edited = item.GetOrCreate<ChangePart>();

            await Driver(grants).UpdateAsync(edited, context);
            item.Apply(edited);

            return context.Updater.ModelState.IsValid;
        }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(context.Updater.ModelState.IsValid, saved.Succeeded);

        return [.. context.Updater.ModelState.Values.SelectMany(entry => entry.Errors).Select(error => error.ErrorMessage)];
    }

    /// <summary>
    /// Saves a change as code that read it with a query of its own does: the content manager never loaded it.
    /// </summary>
    public async Task SaveUnloadedAsync(string id, Action<ChangePart> change)
    {
        var item = FakeChangeTicketService.Copy(Tickets.Items[id]);

        item.Alter(change);
        await Tickets.Handler.UpdatingAsync(new UpdateContentContext(item), item.GetOrCreate<ChangePart>());
        Tickets.Items[id] = FakeChangeTicketService.Copy(item);
    }

    // The committed tickets, as a session of its own reads them: by document id, never the instance a request changed.
    private IStore StoredTickets()
    {
        var session = new Mock<global::YesSql.ISession>();

        session.Setup(value => value.GetAsync<ContentItem>(It.IsAny<long[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((long[] ids, string _, CancellationToken _) => Tickets.Items.Values.Where(item => ids.Contains(item.Id)).Select(FakeChangeTicketService.Copy).ToList());

        var store = new Mock<IStore>();

        store.Setup(value => value.CreateSession(It.IsAny<bool>())).Returns(session.Object);

        return store.Object;
    }

    // Not HttpContextAccessor: its instances share one value, so the driver's would end the handler's.
    private static IHttpContextAccessor RequestOf(string userName)
    {
        var context = userName is null ? null : new DefaultHttpContext { User = TestSecurity.User(userName) };
        var accessor = new Mock<IHttpContextAccessor>();

        accessor.SetupGet(request => request.HttpContext).Returns(context);

        return accessor.Object;
    }

    public static UpdatePartEditorContext PartContext(ChangePartEditViewModel posted)
        => new(
            new ContentTypePartDefinition(nameof(ChangePart), new ContentPartDefinition(nameof(ChangePart)), new System.Text.Json.Nodes.JsonObject()),
            PostedFormUpdateModel.CreateContext(posted));

    public void AddPolicy(string name, ChangeType[] types, params string[] teams)
    {
        var policy = new ApprovalPolicy
        {
            ItemId = "policy-" + name,
            Name = name,
            Title = name,
            Type = TicketsCmdbConstants.Changes.ApprovalType,
            Stages = [.. teams.Select(team => new ApprovalStage { Title = team, Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Team, Value = team }] })],
        };

        policy.Put(new ChangePolicyConditions { ChangeTypes = [.. types] });
        Approvals.Policies.Add(policy);
    }

    public void AddChange(string id, ChangeType type, Dictionary<string, string> answers = null, Action<ChangePart> configure = null)
    {
        var ticket = new ContentItem { Id = Tickets.Items.Count + 1, ContentItemId = id, ContentType = "Change", DisplayText = "Firewall upgrade " + id, Latest = true };
        var part = new ChangePart { Type = type, RiskAnswers = answers ?? [], PlannedStartUtc = WindowStart, PlannedEndUtc = WindowStart.AddHours(2) };

        configure?.Invoke(part);
        ticket.Apply(new TicketPart { Number = "T-" + id, DeskId = "it", StatusId = "s-new", StatusCategory = TicketStatusCategory.New });
        ticket.Apply(part);
        Tickets.Items[id] = ticket;
    }

    public static DateTime WindowStart { get; } = new(2026, 11, 20, 22, 0, 0, DateTimeKind.Utc);

    // An approved standard change template with a plan, as Service desk > Changes > Standard changes keeps it.
    public void AddTemplate(string id, string plan = "Restart the print spooler.")
    {
        var ticket = new ContentItem { Id = Tickets.Items.Count + 1, ContentItemId = id, ContentType = "Change", DisplayText = "Template " + id, Latest = true };

        ticket.Apply(new TicketPart { Number = "T-" + id, DeskId = "it", StatusId = "s-new", StatusCategory = TicketStatusCategory.New });

        var part = new ChangePart { Type = ChangeType.Standard, IsTemplate = true, ImplementationPlan = plan, RiskAnswers = [], PlanWriterIds = ["riley-id"] };

        part.TemplateApproval = new ChangeTemplateApproval { PlanVersion = ChangePlan.VersionOf(part), ApprovedById = "pat-id", ApprovedUtc = _clock.UtcNow };
        ticket.Apply(part);
        Tickets.Items[id] = ticket;
    }

    public ChangePartDisplayDriver Driver(params Permission[] grants)
        => new(
            Changes,
            overlaps: null,
            TestSecurity.Granting(grants),
            RequestOf(UserName),
            UtcLocalClock(),
            Notifier,
            new EchoHtmlLocalizer<ChangePartDisplayDriver>(),
            RecipeRoundTrip.Localizer<ChangePartDisplayDriver>());

    public ContentItem Ticket(string id)
        => Tickets.Items[id];

    // The site's time zone is UTC, so the editor's times are the stored ones.
    private static global::OrchardCore.Modules.ILocalClock UtcLocalClock()
    {
        var clock = new Mock<global::OrchardCore.Modules.ILocalClock>();
        clock.Setup(value => value.GetLocalTimeZoneAsync()).ReturnsAsync(Mock.Of<global::OrchardCore.Modules.ITimeZone>(zone => zone.TimeZoneId == "UTC"));
        clock.Setup(value => value.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => value);

        return clock.Object;
    }

    public ChangePart Part(string id)
        => Tickets.Items[id].GetOrCreate<ChangePart>();
}

/// <summary>
/// Tickets held in memory. An edit works on a copy read from the stored JSON, as a request that loads the ticket does, and
/// runs the change part's handler around it; status moves change the ticket in place.
/// </summary>
internal sealed class FakeChangeTicketService : ITicketService
{
    private readonly InMemoryCatalog<TicketStatus> _statuses;

    public FakeChangeTicketService(InMemoryCatalog<TicketStatus> statuses)
    {
        _statuses = statuses;
    }

    public ChangePartHandler Handler { get; set; }

    /// <summary>
    /// Gets or sets what something else does to a new ticket right after it is saved, such as a workflow.
    /// </summary>
    public Action<ContentItem> Created { get; set; }

    public Dictionary<string, ContentItem> Items { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, List<string>> StatusMoves { get; } = new(StringComparer.Ordinal);

    public Task<ContentItem> GetAsync(string ticketId)
        => Task.FromResult(Items.GetValueOrDefault(ticketId));

    public HashSet<string> OnceKeys { get; } = new(StringComparer.Ordinal);

    public Task<bool> TryMarkOnceAsync(string ticketId, string key, CancellationToken cancellationToken = default)
        => Task.FromResult(OnceKeys.Add(ticketId + "|" + key));

    public async Task<TicketResult> EditAsync(string ticketId, Func<ContentItem, Task<bool>> edit, TicketActor actor = null, CancellationToken cancellationToken = default)
    {
        if (!Items.TryGetValue(ticketId, out var item))
        {
            return new TicketResult { Errors = ["Not found."] };
        }

        var copy = Copy(item);

        await Handler.LoadedAsync(new LoadContentContext(copy), copy.GetOrCreate<ChangePart>());

        if (!await edit(copy))
        {
            return new TicketResult { Ticket = item, Errors = ["Refused."] };
        }

        await Handler.UpdatingAsync(new UpdateContentContext(copy), copy.GetOrCreate<ChangePart>());
        Items[ticketId] = Copy(copy);

        return new TicketResult { Ticket = Items[ticketId] };
    }

    public Task<TicketResult> UpdateAsync(string ticketId, TicketUpdate update, TicketActor actor = null, CancellationToken cancellationToken = default)
    {
        var item = Items[ticketId];
        var status = _statuses.Entries.Single(entry => entry.ItemId == update.StatusId);

        item.Alter<TicketPart>(part =>
        {
            part.StatusId = status.ItemId;
            part.StatusCategory = status.Category;
        });

        if (!StatusMoves.TryGetValue(ticketId, out var moves))
        {
            StatusMoves[ticketId] = moves = [];
        }

        moves.Add(status.Category.ToString());

        return Task.FromResult(new TicketResult { Ticket = item });
    }

    public async Task<TicketResult> CreateAsync(TicketCreateRequest request, CancellationToken cancellationToken = default)
    {
        var item = request.Ticket;

        item.DisplayText = request.Subject;
        item.Alter<TicketPart>(part =>
        {
            part.Number = "T-" + item.ContentItemId;
            part.DeskId = request.DeskId;
            part.StatusId = "s-new";
            part.StatusCategory = TicketStatusCategory.New;
        });

        await Handler.CreatingAsync(new CreateContentContext(item), item.GetOrCreate<ChangePart>());
        item.Id = Items.Count + 1;
        Items[item.ContentItemId] = Copy(item);
        Created?.Invoke(Items[item.ContentItemId]);

        return new TicketResult { Ticket = Items[item.ContentItemId] };
    }

    internal static ContentItem Copy(ContentItem item)
    {
        var copy = JObject.FromObject(item).ToObject<ContentItem>();

        // The database's id, which is not part of the document.
        copy.Id = item.Id;

        return copy;
    }

    public Task<ContentItem> FindByNumberAsync(string number) => throw new NotSupportedException();

    public Task<TicketResult> ReplyAsync(string ticketId, TicketReply reply, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TicketResult> AutoAssignAsync(string ticketId, TicketActor actor = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TicketResult> MergeAsync(string ticketId, string intoTicketId, TicketActor actor = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TicketResult> LinkAsync(string ticketId, global::CrestApps.OrchardCore.Records.RecordRef record, string kind, TicketActor actor = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TicketResult> DeleteAsync(string ticketId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<(IReadOnlyList<ContentItem> Tickets, int Total)> ListAsync(TicketScopedQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TicketResult> RateAsync(string ticketId, int score, string comment, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TicketResult> RecordRatingRequestAsync(string ticketId, bool isSent, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TicketResult> StartApprovalAsync(string ticketId, IReadOnlyList<TicketApprovalStep> steps, string waitingStatusId = null, TicketActor actor = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TicketResult> DecideApprovalAsync(string ticketId, string approverId, string approverName, bool approve, string comment, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<TicketResult> CancelApprovalAsync(string ticketId, string reason, TicketActor actor, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
