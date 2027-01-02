using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.Api;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// The base of the ticket AI tools. They work on every ticket and desk, record the signed-in user, when there is one,
/// as the author or actor, and answer in JSON. Their registrations say who may call them.
/// </summary>
public abstract class TicketAITool : AIFunction
{
    protected static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly JsonElement _jsonSchema;

    protected TicketAITool(string properties, params string[] required)
    {
        var requiredList = required.Length == 0 ? string.Empty : $$""","required":{{JsonSerializer.Serialize(required)}}""";
        _jsonSchema = JsonSerializer.Deserialize<JsonElement>($$"""{"type":"object","properties":{{{properties}}}{{requiredList}},"additionalProperties":false}""");
    }

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var user = arguments.Services is null ? null : AIToolCallerPrincipal.GetSignedIn(arguments.Services);

        return await InvokeAsync(arguments, user, cancellationToken);
    }

    /// <summary>
    /// Runs the tool.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="user">The signed-in caller, or <see langword="null"/> when nobody is signed in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken);

    protected static string Text(AIFunctionArguments arguments, string name)
        => arguments.TryGetFirstString(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    protected static async Task<ContentItem> FindAsync(AIFunctionArguments arguments)
    {
        var id = Text(arguments, "ticket");
        var tickets = arguments.Services.GetRequiredService<ITicketService>();

        return id is null ? null : await tickets.GetAsync(id) ?? await tickets.FindByNumberAsync(id);
    }

    protected static string Json(object value)
        => JsonSerializer.Serialize(value, JsonOptions);

    /// <summary>
    /// A ticket as the model gives it, with the names of its desk, status and priority next to their ids, so an answer
    /// can name them instead of guessing from an id.
    /// </summary>
    protected static async Task<JsonNode> NamedAsync(IServiceProvider services, TicketApiModel model, CancellationToken cancellationToken)
    {
        var node = JsonSerializer.SerializeToNode(model, JsonOptions) as JsonObject;
        var desks = await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(cancellationToken);
        var statuses = await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(cancellationToken);
        var priorities = await services.GetRequiredService<ICatalog<TicketPriority>>().GetAllAsync(cancellationToken);

        node["desk"] = desks.FirstOrDefault(desk => desk.ItemId == model.DeskId)?.Name;
        node["status"] = statuses.FirstOrDefault(status => status.ItemId == model.StatusId)?.Name;
        node["priority"] = priorities.FirstOrDefault(priority => priority.ItemId == model.PriorityId)?.Name;

        return node;
    }

    protected static PartyRef CallerOf(ClaimsPrincipal user)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId ? new PartyRef(PartyKinds.User, userId) : default;
}

/// <summary>
/// Lists the desks, statuses and priorities, so the model can turn names into ids.
/// </summary>
public sealed class ListTicketOptionsTool : TicketAITool
{
    public const string TheName = "listTicketOptions";

    public ListTicketOptionsTool()
        : base(string.Empty)
    {
    }

    public override string Name => TheName;

    public override string Description => "Lists the ticket desks, every status (with its category: New, Open, Pending, OnHold, Solved or Closed) and priority, and the categories of tickets (such as Hardware > Laptop), each with the id the other ticket tools take.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var desks = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(cancellationToken))
            .Select(desk => new { id = desk.ItemId, name = desk.Name });

        var statuses = (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(cancellationToken))
            .OrderBy(status => status.Order)
            .Select(status => new { id = status.ItemId, name = status.Name, category = status.Category.ToString() });
        var priorities = (await services.GetRequiredService<ICatalog<TicketPriority>>().GetAllAsync(cancellationToken))
            .OrderBy(priority => priority.Rank)
            .Select(priority => new { id = priority.ItemId, name = priority.Name });

        var categories = (await services.GetRequiredService<ITicketCategoryService>().ListAsync(TicketsConstants.DefaultContentType, cancellationToken: cancellationToken))
            .Select(category => new { id = category.Id, name = category.PathText });

        return Json(new { desks, statuses, priorities, categories });
    }
}

/// <summary>
/// Finds tickets.
/// </summary>
public sealed class SearchTicketsTool : TicketAITool
{
    public const string TheName = "searchTickets";

    public SearchTicketsTool()
        : base("""
            "query": { "type": "string", "description": "A ticket number or words of the subject." },
            "status": { "type": "string", "description": "Status categories, comma separated: New, Open, Pending, OnHold, Solved, Closed." },
            "deskId": { "type": "string", "description": "Only this desk's tickets." },
            "assignee": { "type": "string", "description": "'me' (the signed-in user), 'unassigned' or a user id." },
            "take": { "type": "integer", "description": "How many to return, at most 25. Defaults to 10." }
            """)
    {
    }

    public override string Name => TheName;

    public override string Description => "Finds tickets, latest change first: by number or subject words, status category, desk and assignee. Returns each ticket's id, number, subject, status, priority, people and times.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var take = AIModuleTools.TryReadInt(arguments, "take", out var number) && number is { } count ? Math.Clamp(count, 1, 25) : 10;
        var query = new TicketQuery
        {
            Search = Text(arguments, "query"),
            DeskIds = Text(arguments, "deskId") is { } deskId ? [deskId] : [],
            Categories = [.. (Text(arguments, "status") ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(value => Enum.TryParse<TicketStatusCategory>(value, ignoreCase: true, out var category) ? category : (TicketStatusCategory?)null)
                .Where(category => category.HasValue)
                .Select(category => category.Value)],
            Assignee = Text(arguments, "assignee"),
            Take = take,
        };

        var desks = await arguments.Services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(cancellationToken);
        var scoped = new TicketScopedQuery
        {
            Query = query,
            AllDeskIds = [.. desks.Select(desk => desk.ItemId)],
            UserId = user?.FindFirstValue(ClaimTypes.NameIdentifier),
        };

        var (tickets, total) = await arguments.Services.GetRequiredService<ITicketService>().ListAsync(scoped, cancellationToken);

        var named = new List<JsonNode>();

        foreach (var ticket in tickets)
        {
            named.Add(await NamedAsync(arguments.Services, TicketApiModel.From(ticket), cancellationToken));
        }

        return Json(new { total, tickets = named });
    }
}

/// <summary>
/// Reads a ticket and its latest replies, notes and events.
/// </summary>
public sealed class GetTicketTool : TicketAITool
{
    public const string TheName = "getTicket";

    public GetTicketTool()
        : base("""
            "ticket": { "type": "string", "description": "The ticket's id or number, such as T-1042." }
            """, "ticket")
    {
    }

    public override string Name => TheName;

    public override string Description => "Reads a ticket: its values and its latest 20 replies, internal notes and events, newest first.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindAsync(arguments) is not { } ticket)
        {
            return "No ticket has that id or number.";
        }

        var page = await arguments.Services.GetRequiredService<ITimelineService>().ListAsync(new TimelineQuery
        {
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            IncludeInternal = true,
            Take = 20,
        }, cancellationToken);

        return Json(new { ticket = await NamedAsync(arguments.Services, TicketApiModel.From(ticket), cancellationToken), entries = page.Entries.Select(entry => TicketApiEntry.From(entry, [], null)) });
    }
}

/// <summary>
/// Opens a ticket for a requester.
/// </summary>
public sealed class CreateTicketTool : TicketAITool
{
    public const string TheName = "createTicket";

    public CreateTicketTool()
        : base("""
            "subject": { "type": "string", "description": "A short summary of the problem." },
            "body": { "type": "string", "description": "The description, as the requester gave it." },
            "deskId": { "type": "string", "description": "The desk, from listTicketOptions." },
            "priorityId": { "type": "string", "description": "The priority, from listTicketOptions. The category's or the desk's default when left out." },
            "categoryId": { "type": "string", "description": "The category, from listTicketOptions, when tickets have categories." },
            "requesterName": { "type": "string", "description": "The requester's name." },
            "requesterEmail": { "type": "string", "description": "The requester's e-mail." }
            """, "subject", "body", "deskId")
    {
    }

    public override string Name => TheName;

    public override string Description => "Opens a ticket on a desk, for the requester named, and returns it with its number.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var desk = Text(arguments, "deskId") is { } deskId ? await services.GetRequiredService<ICatalog<TicketDesk>>().FindByIdAsync(deskId, cancellationToken) : null;

        if (desk is null)
        {
            return "Name a desk from listTicketOptions.";
        }

        var name = Text(arguments, "requesterName");
        var email = Text(arguments, "requesterEmail");
        var result = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Ticket = await services.GetRequiredService<IContentManager>().NewAsync(TicketsConstants.DefaultContentType),
            ContentType = TicketsConstants.DefaultContentType,
            Subject = Text(arguments, "subject"),
            Body = Text(arguments, "body"),
            DeskId = desk.ItemId,
            PriorityId = Text(arguments, "priorityId"),
            CategoryId = Text(arguments, "categoryId"),
            RequesterContact = name is null && email is null ? null : new ContactInfo { Name = name, Email = email },
            Channel = TicketsConstants.Channels.Agent,
            CreatedBy = CallerOf(user),
        }, cancellationToken);

        return result.Succeeded
            ? Json(TicketApiModel.From(result.Ticket))
            : "The ticket wasn't opened: " + string.Join(" ", result.Errors);
    }
}

/// <summary>
/// Sends a public reply or adds an internal note.
/// </summary>
public sealed class AddTicketReplyTool : TicketAITool
{
    public const string TheName = "addTicketReply";

    public AddTicketReplyTool()
        : base("""
            "ticket": { "type": "string", "description": "The ticket's id or number." },
            "body": { "type": "string", "description": "The text." },
            "internal": { "type": "boolean", "description": "True for an internal note the requester never sees; false (the default) for a public reply sent to them." },
            "setStatusId": { "type": "string", "description": "A status to move the ticket to with a public reply, from listTicketOptions." }
            """, "ticket", "body")
    {
    }

    public override string Name => TheName;

    public override string Description => "Sends a public reply to the requester of a ticket, or adds an internal note, as the user. A public reply is e-mailed to the requester, so only send one the user asked for.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // A public reply can't be taken back once it is e-mailed, so a misspelled "internal" adds nothing either.
        var declared = JsonSchema.GetProperty("properties");

        if (arguments.Keys.FirstOrDefault(name => !declared.TryGetProperty(name, out _)) is { } unknown)
        {
            return $"Nothing was added: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        if (await FindAsync(arguments) is not { } ticket)
        {
            return "No ticket has that id or number.";
        }

        if (!AIModuleTools.TryReadBool(arguments, "internal", out var flag))
        {
            return "Nothing was added: internal must be true for an internal note or false for a public reply.";
        }

        var isInternal = flag == true;

        var result = await arguments.Services.GetRequiredService<ITicketService>().ReplyAsync(ticket.ContentItemId, new TicketReply
        {
            Body = Text(arguments, "body"),
            IsInternal = isInternal,
            Author = CallerOf(user),
            AuthorName = user?.Identity?.Name,
            Channel = TicketsConstants.Channels.Agent,
            SetStatusId = isInternal ? null : Text(arguments, "setStatusId"),
        }, cancellationToken);

        return result.Succeeded
            ? Json(TicketApiModel.From(result.Ticket ?? ticket))
            : "Nothing was added: " + string.Join(" ", result.Errors);
    }
}

/// <summary>
/// Changes a ticket's status, priority, team or assignee.
/// </summary>
public sealed class UpdateTicketTool : TicketAITool
{
    public const string TheName = "updateTicket";

    public UpdateTicketTool()
        : base("""
            "ticket": { "type": "string", "description": "The ticket's id or number." },
            "statusId": { "type": "string", "description": "The new status, from listTicketOptions." },
            "priorityId": { "type": "string", "description": "The new priority, from listTicketOptions." },
            "teamId": { "type": "string", "description": "The new team; an empty text clears it." },
            "assigneeId": { "type": "string", "description": "The user to assign it to; an empty text unassigns it." },
            "categoryId": { "type": "string", "description": "The new category, from listTicketOptions; an empty text clears it. Only the category changes." }
            """, "ticket")
    {
    }

    public override string Name => TheName;

    public override string Description => "Changes a ticket's status, priority, category, team or assignee. Values left out stay as they are.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindAsync(arguments) is not { } ticket)
        {
            return "No ticket has that id or number.";
        }

        var update = new TicketUpdate
        {
            StatusId = Text(arguments, "statusId"),
            PriorityId = Text(arguments, "priorityId"),
            TeamId = arguments.TryGetFirstString("teamId", out var teamId) ? teamId?.Trim() ?? string.Empty : null,
            AssigneeId = arguments.TryGetFirstString("assigneeId", out var assigneeId) ? assigneeId?.Trim() ?? string.Empty : null,
            CategoryId = arguments.TryGetFirstString("categoryId", out var categoryId) ? categoryId?.Trim() ?? string.Empty : null,
        };

        var result = await arguments.Services.GetRequiredService<ITicketService>().UpdateAsync(
            ticket.ContentItemId,
            update,
            TicketActor.User(user?.FindFirstValue(ClaimTypes.NameIdentifier), user?.Identity?.Name),
            cancellationToken);

        return result.Succeeded
            ? Json(TicketApiModel.From(result.Ticket ?? ticket))
            : "Nothing changed: " + string.Join(" ", result.Errors);
    }
}
