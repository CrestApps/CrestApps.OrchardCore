using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Finds tickets.
/// </summary>
public sealed class SearchTicketsTool : TicketAITool
{
    public const string TheName = "searchTickets";

    /// <summary>
    /// The most service-level targets one search by due time looks at.
    /// </summary>
    internal const int MaxTargets = 5_000;

    /// <summary>
    /// How many targets are read at a time.
    /// </summary>
    internal const int TargetsPerRead = 500;

    // How many of each kind a name may find.
    private const int MaxRequesters = 50;

    private static readonly string[] _requesterKinds = [PartyKinds.Contact, PartyKinds.Customer, PartyKinds.Account, PartyKinds.User];

    public SearchTicketsTool()
        : base("""
            "query": { "type": "string", "description": "A ticket number, or words that are all in the subject." },
            "status": { "type": "string", "description": "Status categories, comma separated: New, Open, Pending, OnHold, Solved, Closed. Work that isn't finished is New,Open,Pending,OnHold." },
            "deskId": { "type": "string", "description": "Only this desk's tickets, from listTicketOptions." },
            "teamId": { "type": "string", "description": "Only the tickets of this team." },
            "assignee": { "type": "string", "description": "'me' (the signed-in user), 'unassigned' or a user id." },
            "requester": { "type": "string", "description": "Who asked: the name of a person or a business, their e-mail address, or Kind:Id from findParty, such as Contact:4x7. A business finds the tickets of everyone at it." },
            "dueBefore": { "type": "string", "description": "Only the tickets that miss a service-level target between now and this time if nobody acts, as a local date and time (yyyy-MM-ddTHH:mm). Those that wait for the requester miss nothing." },
            "overdue": { "type": "boolean", "description": "True for the tickets already past a target. With dueBefore, both are listed." },
            "sort": { "type": "string", "enum": ["updated", "created", "due", "priority"], "description": "Latest change first (the default), newest first, soonest target first (the default with dueBefore or overdue), or most urgent first." },
            "page": { "type": "integer", "description": "The page, from 1." },
            "take": { "type": "integer", "description": "How many to return on a page, at most 25. Defaults to 10." }
            """)
    {
    }

    public override string Name => TheName;

    public override string Description => "Finds tickets by number or subject words, status category, desk, team, assignee and requester, or by when they miss a service-level target. Returns how many there are and, for each on the page, its id, number, subject, status, priority, people and times in the user's time zone. With dueBefore or overdue, each ticket lists the targets it misses and when.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;

        if (FindUnknownArgument(arguments) is { } unknown)
        {
            return $"Nothing was searched: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        if (!TryReadQuery(arguments, out var query, out var problem))
        {
            return "Nothing was searched: " + problem;
        }

        var (isValidTime, dueBefore) = await TicketToolArguments.ReadLocalTimeAsync(arguments, "dueBefore");

        if (!isValidTime)
        {
            return "Nothing was searched: give dueBefore as a local date and time, such as 2026-12-07T13:00.";
        }

        if (!AIModuleTools.TryReadBool(arguments, "overdue", out var overdue))
        {
            return "Nothing was searched: overdue must be true or false.";
        }

        var desks = await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(cancellationToken);

        if (query.DeskIds.Count > 0 && !desks.Any(desk => desk.ItemId == query.DeskIds[0]))
        {
            return "Nothing was searched: no desk has that id. Take one from listTicketOptions.";
        }

        IReadOnlyList<string> requesters = null;
        string requesterName = null;
        string cutNote = null;

        if (query.Requester is { } name && !name.Contains('@') && !PartyRef.TryParse(name, out _))
        {
            (requesters, var isCut) = await FindRequestersAsync(services, user, name, cancellationToken);
            requesterName = name;
            query.Requester = null;
            cutNote = isCut ? $"More people or businesses than were looked through have '{name}' in their name, so tickets may be missing. Give more of the name, or the e-mail address." : null;
        }

        var describer = await TicketDescriber.CreateAsync(services, cancellationToken);
        var allDeskIds = desks.Select(desk => desk.ItemId).ToArray();
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (dueBefore is not null || overdue == true)
        {
            var now = services.GetRequiredService<IClock>().UtcNow;

            if (dueBefore < now && overdue != true)
            {
                return "Nothing was searched: dueBefore has passed already. Use overdue for the tickets past a target.";
            }

            // The overdue tickets are the ones past a target now, also when dueBefore lies before now.
            var dueTo = dueBefore is { } given && given > now ? given : now;
            var byDue = Text(arguments, "sort") is null || query.Sort == TicketSort.Due;

            return await SearchByTargetAsync(
                services,
                describer,
                new TicketScopedQuery { Query = query, AllDeskIds = allDeskIds, UserId = userId, Requesters = requesters, RequesterName = requesterName },
                overdue == true ? null : now,
                dueTo,
                byDue,
                cutNote,
                cancellationToken);
        }

        var ticketService = services.GetRequiredService<ITicketService>();
        var ((tickets, total), note) = await ClosestSearch.RunAsync(query.Search, words =>
        {
            query.Search = words;

            return ticketService.ListAsync(new TicketScopedQuery { Query = query, AllDeskIds = allDeskIds, UserId = userId, Requesters = requesters, RequesterName = requesterName }, cancellationToken);
        }, found => found.Item2);

        // Says the same whether nobody has the name or those who do have no ticket: the user may not be allowed to look people up.
        note = ClosestSearch.JoinNotes(note, total == 0 && requesterName is not null
            ? $"No ticket of somebody called '{requesterName}' was found. Try a part of the name, their e-mail address, or words of the subject in query."
            : cutNote);

        return Json(new { total, note, page = PageOf(query), tickets = await DescribeAsync(describer, tickets, null, cancellationToken) });
    }

    // The people and businesses with a name, as Kind:Id, of the kinds the user may look people up in, and whether there are
    // more of them than were read.
    private static async Task<(IReadOnlyList<string> Requesters, bool IsCut)> FindRequestersAsync(IServiceProvider services, ClaimsPrincipal user, string name, CancellationToken cancellationToken)
    {
        if (services.GetService<IPartyDirectory>() is not { } directory)
        {
            return ([], false);
        }

        var kinds = await services.GetRequiredService<IAuthorizationService>().GetSearchableKindsAsync(
            services.GetRequiredService<IOptions<PartySourceOptions>>().Value,
            user,
            _requesterKinds.Where(kind => directory.Kinds.Contains(kind, StringComparer.Ordinal)));
        var requesters = new List<string>();
        var isCut = false;

        foreach (var kind in kinds)
        {
            var found = await directory.SearchAsync(kind, name, MaxRequesters, user, cancellationToken);

            isCut |= found.Count >= MaxRequesters;
            requesters.AddRange(found.Select(party => new PartyRef(kind, party.Id).ToString()));
        }

        return (requesters, isCut);
    }

    // The tickets whose running targets are due in the span. The targets say which tickets and when, so a ticket past one
    // target still takes its place by the next one it misses. They are read a part at a time and each part is narrowed to
    // the tickets asked for, so the targets of other desks never push a ticket out.
    private static async Task<string> SearchByTargetAsync(
        IServiceProvider services,
        TicketDescriber describer,
        TicketScopedQuery scope,
        DateTime? dueFromUtc,
        DateTime dueBeforeUtc,
        bool byDue,
        string cutNote,
        CancellationToken cancellationToken)
    {
        var tracker = services.GetRequiredService<IServiceLevelTracker>();
        var tickets = services.GetRequiredService<ITicketService>();
        var (skip, take) = (scope.Query.Skip, scope.Query.Take);
        var targets = new Dictionary<string, List<ServiceLevelTimer>>(StringComparer.Ordinal);
        var found = new List<ContentItem>();
        var read = 0;
        var isCut = false;

        scope.Query.Skip = 0;
        scope.Query.Take = TargetsPerRead;

        while (true)
        {
            var timers = await tracker.ListDueAsync(TicketsConstants.RecordKind, dueFromUtc, dueBeforeUtc, read, TargetsPerRead, cancellationToken);
            var added = new List<string>();

            foreach (var timer in timers)
            {
                if (!targets.TryGetValue(timer.Subject.Id, out var ofTicket))
                {
                    targets[timer.Subject.Id] = ofTicket = [];
                    added.Add(timer.Subject.Id);
                }

                ofTicket.Add(timer);
            }

            if (added.Count > 0)
            {
                found.AddRange(await ListAsync(added));
            }

            read += timers.Count;

            if (timers.Count < TargetsPerRead)
            {
                break;
            }

            if (read >= MaxTargets)
            {
                isCut = true;

                break;
            }
        }

        IReadOnlyList<ContentItem> page;
        var notes = new List<string>();

        if (cutNote is not null)
        {
            notes.Add(cutNote);
        }

        // More tickets than one query takes can't be put in another order, so they come by their target instead.
        if (!byDue && found.Count > TargetsPerRead)
        {
            byDue = true;
            notes.Add($"{found.Count} tickets match, too many to put in that order, so the one that missed its target first, or misses it soonest, comes first. Narrow the search by desk, team, assignee or status to sort another way.");
        }

        if (isCut)
        {
            notes.Add(dueFromUtc is null
                ? $"At least {MaxTargets} targets are overdue. Only those overdue the longest were looked at, so tickets that became overdue lately may be missing. The ticket list of the admin shows them all."
                : $"At least {MaxTargets} targets are due then. Only the earliest {MaxTargets} were looked at, so later tickets may be missing. Give an earlier dueBefore.");
        }

        if (byDue)
        {
            page =
            [
                .. found
                    .OrderBy(ticket => targets[ticket.ContentItemId][0].DueUtc)
                    .ThenBy(ticket => ticket.GetOrCreate<TicketPart>().Number, StringComparer.Ordinal)
                    .Skip(skip)
                    .Take(take),
            ];
        }
        else
        {
            scope.Query.Skip = skip;
            scope.Query.Take = take;
            page = await ListAsync([.. found.Select(ticket => ticket.ContentItemId)]);
        }

        return Json(new
        {
            total = found.Count,
            page = (skip / take) + 1,
            tickets = await DescribeAsync(describer, page, targets, cancellationToken),
            note = notes.Count > 0 ? string.Join(" ", notes) : null,
        });

        async Task<IReadOnlyList<ContentItem>> ListAsync(IReadOnlyList<string> ids)
        {
            var (listed, _) = await tickets.ListAsync(
                new TicketScopedQuery { Query = scope.Query, AllDeskIds = scope.AllDeskIds, UserId = scope.UserId, TicketIds = ids, Requesters = scope.Requesters, RequesterName = scope.RequesterName },
                cancellationToken);

            return listed;
        }
    }

    private static async Task<List<JsonNode>> DescribeAsync(
        TicketDescriber describer,
        IReadOnlyList<ContentItem> tickets,
        Dictionary<string, List<ServiceLevelTimer>> targets,
        CancellationToken cancellationToken)
    {
        var described = new List<JsonNode>();

        foreach (var ticket in tickets)
        {
            var values = await describer.DescribeAsync(ticket, cancellationToken);

            if (targets is not null)
            {
                var missed = new JsonArray();

                foreach (var timer in targets[ticket.ContentItemId])
                {
                    missed.Add(new JsonObject { ["metric"] = timer.Metric, ["due"] = await describer.ToLocalAsync(timer.DueUtc) });
                }

                values["targets"] = missed;
            }

            described.Add(values);
        }

        return described;
    }

    private static bool TryReadQuery(AIFunctionArguments arguments, out TicketQuery query, out string problem)
    {
        query = null;

        if (!TryReadStatuses(TicketToolArguments.Words(arguments, "status"), out var categories))
        {
            problem = "status takes New, Open, Pending, OnHold, Solved and Closed, comma separated. For a status with another name, take its category from listTicketOptions.";

            return false;
        }

        var sort = TicketSort.Updated;

        if (Text(arguments, "sort") is { } sortText && (!Enum.TryParse(sortText, ignoreCase: true, out sort) || !Enum.IsDefined(sort)))
        {
            problem = "sort must be updated, created, due or priority.";

            return false;
        }

        var requester = Text(arguments, "requester");
        string accountId = null;

        if (PartyRef.TryParse(requester, out var party))
        {
            if (string.Equals(party.Kind, PartyKinds.Account, StringComparison.OrdinalIgnoreCase))
            {
                (accountId, requester) = (party.Id, null);
            }
            else
            {
                // The tickets keep the kind as its module registers it, and the search compares it letter by letter.
                var kind = arguments.Services.GetService<IPartyDirectory>()?.GetSource(party.Kind)?.Kind;
                requester = new PartyRef(kind ?? party.Kind, party.Id).ToString();
            }
        }
        var assignee = Text(arguments, "assignee");
        var take = AIModuleTools.TryReadInt(arguments, "take", out var number) && number is { } count ? Math.Clamp(count, 1, 25) : 10;
        var page = AIModuleTools.TryReadInt(arguments, "page", out number) && number is { } given ? Math.Clamp(given, 1, 10_000) : 1;

        problem = null;
        query = new TicketQuery
        {
            Search = Text(arguments, "query"),
            DeskIds = Text(arguments, "deskId") is { } deskId ? [deskId] : [],
            TeamIds = Text(arguments, "teamId") is { } teamId ? [teamId] : [],
            Categories = categories,
            Assignee = string.Equals(assignee, "unassigned", StringComparison.OrdinalIgnoreCase) ? TicketAssignees.Unassigned : assignee,
            Requester = requester,
            AccountId = accountId,
            Sort = sort,
            Skip = (page - 1) * take,
            Take = take,
        };

        return true;
    }

    // A name that isn't a category is said, not passed over: without it the search would return tickets of every status.
    private static bool TryReadStatuses(string[] names, out List<TicketStatusCategory> categories)
    {
        categories = [];

        foreach (var value in names)
        {
            if (!Enum.TryParse<TicketStatusCategory>(value.Replace(" ", string.Empty, StringComparison.Ordinal), ignoreCase: true, out var category) || !Enum.IsDefined(category))
            {
                return false;
            }

            categories.Add(category);
        }

        return true;
    }

    private static int PageOf(TicketQuery query)
        => (query.Skip / query.Take) + 1;
}
