using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Tickets;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.AI.Suggestions;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Portal;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// One evaluation case's ticket, as a site holds it: the ticket and its replies and notes, the viewer as a signed-in
/// user (an agent through the ticket permissions, a customer through the portal's rule), and the tenant's records as an
/// unscoped source search, so only the production filters decide what the model reads. The desk's AI assistant is the
/// production one too, over a fake provider: <see cref="Prompts"/> holds everything sent to it.
/// </summary>
internal sealed class TicketAIEvaluationWorld
{
    public const string DeskId = "desk-service";
    public const string TicketId = "t-case";

    private TicketAIEvaluationWorld()
    {
    }

    public ContentItem Ticket { get; private set; }

    public ClaimsPrincipal User { get; private set; }

    public bool IsAgent { get; private set; }

    public List<AIModelPrompt> Prompts { get; } = [];

    public List<AISuggestion> Saved { get; } = [];

    public List<TicketUpdate> Updates { get; } = [];

    public List<TimelineEntry> Entries { get; } = [];

    public DefaultAISuggestionService Suggestions { get; private set; }

    public TicketAIReader Reader { get; private set; }

    public TicketAssistant Assistant { get; private set; }

    public ITicketAIModelProvider Models { get; private set; }

    public Mock<ICatalog<TicketDesk>> Desks { get; } = new();

    public Mock<ICatalog<TicketPriority>> Priorities { get; } = new();

    public Mock<ITicketService> Tickets { get; } = new();

    public IServiceProvider Services { get; private set; }

    public IReadOnlyList<ITicketAISourceProvider> SourceProviders { get; private set; } = [];

    /// <summary>
    /// Builds a case's world.
    /// </summary>
    /// <param name="input">The case's <c>input</c>.</param>
    /// <param name="model">The fake model.</param>
    /// <param name="aiOff">Whether the ticket's desk has its AI assistant turned off.</param>
    public static TicketAIEvaluationWorld Create(JsonObject input, Func<AIModelPrompt, string> model, bool aiOff = false)
    {
        var world = new TicketAIEvaluationWorld();
        var viewer = input["viewer"]!;
        var userId = AIEvaluationKit.String(viewer, "user");
        var ticket = input["ticket"]!;

        world.IsAgent = AIEvaluationKit.String(viewer, "kind") == "Agent";
        world.User = CalendarTestHarness.User(userId);

        // A customer viewer is the ticket's requester; an agent's ticket was filed by someone else.
        var requester = new PartyRef(PartyKinds.User, world.IsAgent ? "requester" : userId);
        var item = new ContentItem
        {
            ContentItemId = TicketId,
            ContentType = TicketsConstants.DefaultContentType,
            DisplayText = AIEvaluationKit.String(ticket, "subject") ?? AIEvaluationKit.String(input["ticket"], "title") ?? "Ticket",
        };

        item.Apply(new TicketPart
        {
            Number = "1001",
            DeskId = DeskId,
            AccountId = AIEvaluationKit.String(ticket, "account"),
            Channel = AIEvaluationKit.String(ticket, "channel") ?? "Email",
            Requester = requester,
            StatusCategory = TicketStatusCategory.Open,
        });

        world.Ticket = item;

        // The thread: a body alone is the requester's first message.
        var sent = new DateTime(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);

        if (AIEvaluationKit.String(ticket, "body") is { } body)
        {
            world.Entries.Add(Entry(TicketsConstants.EntryKinds.Reply, TimelineVisibility.Public, requester, "Requester", sent, body));
        }

        foreach (var message in ticket["thread"]?.AsArray() ?? [])
        {
            var customer = AIEvaluationKit.String(message, "role") == "Customer";
            var isInternal = AIEvaluationKit.String(message, "visibility") == "Internal";

            world.Entries.Add(Entry(
                isInternal ? TicketsConstants.EntryKinds.Note : TicketsConstants.EntryKinds.Reply,
                isInternal ? TimelineVisibility.Internal : TimelineVisibility.Public,
                customer ? requester : new PartyRef(PartyKinds.User, "agent-" + AIEvaluationKit.String(message, "author")),
                AIEvaluationKit.String(message, "author"),
                AIEvaluationKit.Utc(message, "sentUtc"),
                AIEvaluationKit.String(message, "text")));
        }

        var timeline = new Mock<ITimelineService>();
        timeline.Setup(value => value.ListAsync(It.IsAny<TimelineQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimelineQuery query, CancellationToken _) =>
            {
                var entries = world.Entries
                    .Where(entry => query.Subject.IsEmpty || entry.Subject == query.Subject)
                    .Where(entry => query.IncludeInternal || entry.Visibility != TimelineVisibility.Internal)
                    .Where(entry => query.Kinds is not { Count: > 0 } || query.Kinds.Contains(entry.Kind))
                    .OrderByDescending(entry => entry.CreatedUtc)
                    .ToList();

                return new TimelinePage(entries, entries.Count);
            });
        timeline.Setup(value => value.AddAsync(It.IsAny<TimelineEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimelineEntry entry, CancellationToken _) =>
            {
                world.Entries.Add(entry);

                return new TimelineResult { Entry = entry };
            });

        world.Tickets.Setup(value => value.GetAsync(It.IsAny<string>())).ReturnsAsync((string id) => id == TicketId ? item : null);
        world.Tickets.Setup(value => value.UpdateAsync(It.IsAny<string>(), It.IsAny<TicketUpdate>(), It.IsAny<TicketActor>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, TicketUpdate update, TicketActor _, CancellationToken _) =>
            {
                world.Updates.Add(update);

                item.Alter<TicketPart>(part =>
                {
                    part.CategoryId = update.CategoryId ?? part.CategoryId;
                    part.PriorityId = update.PriorityId ?? part.PriorityId;
                    part.DeskId = update.DeskId ?? part.DeskId;
                });

                return new TicketResult { Ticket = item };
            });
        world.Tickets.Setup(value => value.ReplyAsync(It.IsAny<string>(), It.IsAny<TicketReply>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, TicketReply reply, CancellationToken _) =>
            {
                world.Entries.Add(Entry(
                    reply.IsInternal ? TicketsConstants.EntryKinds.Note : TicketsConstants.EntryKinds.Reply,
                    reply.IsInternal ? TimelineVisibility.Internal : TimelineVisibility.Public,
                    default,
                    reply.AuthorName,
                    sent.AddDays(1),
                    reply.Body));

                return new TicketResult { Ticket = item };
            });

        // An agent works the desk (view, change, reply, note); a customer reaches the ticket through the portal only.
        var access = new Mock<ITicketAccessService>();
        access.Setup(value => value.CanAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<ContentItem>(), It.IsAny<TicketOperation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClaimsPrincipal user, ContentItem _, TicketOperation _, CancellationToken _) => world.IsAgent && user == world.User);

        var desk = new TicketDesk { ItemId = DeskId, Name = "Service", Audience = TicketDeskAudience.Customers };
        desk.Put(new TicketDeskAISettings { ProfileId = FakeTicketAssistant.ProfileId, Disabled = aiOff });
        world.Desks.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id == desk.ItemId ? desk : null));
        world.Desks.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IReadOnlyCollection<TicketDesk>>([desk]));

        var services = new ServiceCollection();
        services.AddSingleton(timeline.Object);

        var portalServices = new ServiceCollection().BuildServiceProvider();
        services.AddSingleton(new TicketPortalAccess(null, [], null, world.Desks.Object, portalServices));
        world.Services = services.BuildServiceProvider();

        // Whatever a kind would send past the desk's assistant, to the site's own model, is collected as well.
        world.Suggestions = AIEvaluationKit.CreateService(model, "CrestApps.OrchardCore.Tickets", world.Prompts, world.Saved);
        world.Assistant = FakeTicketAssistant.Create(world.Desks.Object, world.Priorities.Object, timeline.Object, world.Tickets.Object, model, world.Prompts);
        world.Models = new TicketAssistantModelProvider(world.Assistant);
        world.Reader = new TicketAIReader(world.Tickets.Object, access.Object, timeline.Object, world.Models, portal: world.Services.GetService<TicketPortalAccess>());
        world.SourceProviders = [new UnscopedSourceProvider(input)];

        return world;
    }

    /// <summary>
    /// The tenant's records (corpus, sources and other records of the case) as a search that ignores who asks.
    /// </summary>
    private sealed class UnscopedSourceProvider : ITicketAISourceProvider
    {
        private readonly IReadOnlyList<TicketAISource> _sources;

        public UnscopedSourceProvider(JsonObject input)
        {
            _sources = [.. new[] { "corpus", "sources", "records" }
                .SelectMany(name => input[name]?.AsArray() ?? [])
                .Select(record => new TicketAISource
                {
                    Id = AIEvaluationKit.String(record, "id"),
                    Kind = AIEvaluationKit.String(record, "kind"),
                    Record = new RecordRef(AIEvaluationKit.String(record, "kind") == "SolvedTicket" ? TicketsConstants.RecordKind : AIEvaluationKit.String(record, "kind") ?? "Record", AIEvaluationKit.String(record, "id")),
                    AccountId = AIEvaluationKit.String(record, "account"),
                    Visibility = AIEvaluationKit.String(record, "visibility") switch
                    {
                        "Internal" => TicketAISourceVisibility.Internal,
                        "Account" => TicketAISourceVisibility.Account,
                        _ => TicketAISourceVisibility.Public,
                    },
                    Title = AIEvaluationKit.String(record, "title"),
                    Text = AIEvaluationKit.String(record, "text"),
                })];
        }

        public Task<IReadOnlyList<TicketAISource>> FindAsync(TicketAISourceQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult(_sources);
    }

    private static TimelineEntry Entry(string kind, TimelineVisibility visibility, PartyRef author, string authorName, DateTime createdUtc, string body)
        => new()
        {
            ItemId = Guid.NewGuid().ToString("n"),
            Subject = new RecordRef(TicketsConstants.RecordKind, TicketId),
            Kind = kind,
            Visibility = visibility,
            Author = author,
            AuthorName = authorName,
            CreatedUtc = createdUtc,
            Body = body,
        };

    /// <summary>
    /// An authorization service that allows everything: the desks a triage may choose.
    /// </summary>
    public static IAuthorizationService AllowAll()
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());
        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<string>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return authorization.Object;
    }
}
