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
        => TicketToolArguments.Text(arguments, name);

    protected static Task<ContentItem> FindAsync(AIFunctionArguments arguments)
        => FindAsync(arguments.Services.GetRequiredService<ITicketService>(), Text(arguments, "ticket"));

    /// <summary>
    /// Finds a ticket by its id or number.
    /// </summary>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="idOrNumber">The id or the number, or <see langword="null"/>.</param>
    /// <returns>The ticket, or <see langword="null"/>.</returns>
    internal static async Task<ContentItem> FindAsync(ITicketService tickets, string idOrNumber)
        => string.IsNullOrEmpty(idOrNumber) ? null : await tickets.GetAsync(idOrNumber) ?? await tickets.FindByNumberAsync(idOrNumber);

    protected static string Json(object value)
        => JsonSerializer.Serialize(value, JsonOptions);

    /// <summary>
    /// A ticket as the model reads it: with the names of its desk, status, priority, team and person next to their ids,
    /// and its times in the user's time zone.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="ticket">The ticket.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ticket as JSON text.</returns>
    protected static async Task<string> DescribeAsync(IServiceProvider services, ContentItem ticket, CancellationToken cancellationToken)
    {
        var describer = await TicketDescriber.CreateAsync(services, cancellationToken);

        return Json(await describer.DescribeAsync(ticket, cancellationToken));
    }

    /// <summary>
    /// Gets the first argument of a call that the tool doesn't declare: a misspelled argument must not be passed over,
    /// as the call would do something else than was asked.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <returns>The argument's name, or <see langword="null"/> when the tool declares them all.</returns>
    protected string FindUnknownArgument(AIFunctionArguments arguments)
    {
        var declared = JsonSchema.GetProperty("properties");

        return arguments.Keys.FirstOrDefault(name => !declared.TryGetProperty(name, out _));
    }

    /// <summary>
    /// The signed-in user as the actor of a change.
    /// </summary>
    /// <param name="user">The user, or <see langword="null"/>.</param>
    /// <returns>The actor.</returns>
    protected static TicketActor ActorOf(ClaimsPrincipal user)
        => TicketActor.User(user?.FindFirstValue(ClaimTypes.NameIdentifier), user?.Identity?.Name);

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

        var describer = await TicketDescriber.CreateAsync(arguments.Services, cancellationToken);
        var entries = new List<JsonNode>();

        foreach (var entry in page.Entries)
        {
            entries.Add(await describer.DescribeAsync(entry));
        }

        return Json(new { ticket = await describer.DescribeAsync(ticket, cancellationToken), entries });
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
            ? await DescribeAsync(services, result.Ticket, cancellationToken)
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
        if (FindUnknownArgument(arguments) is { } unknown)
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
            ? await DescribeAsync(arguments.Services, result.Ticket ?? ticket, cancellationToken)
            : "Nothing was added: " + string.Join(" ", result.Errors);
    }
}
