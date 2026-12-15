using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets.Controllers;
using CrestApps.OrchardCore.Tickets.Messaging;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Modules;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.Api;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// The base of the ticket AI tools: each acts as the signed-in user, within the tickets they may view and the actions
/// they may take, and answers in JSON.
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

        // The chat hubs publish the caller through IUserAccessor for the whole invocation; the request's user is the
        // fallback, as a hub call may have no request of its own.
        var published = arguments.Services.GetService<IUserAccessor>()?.User;
        var caller = published?.Identity?.IsAuthenticated == true
            ? published
            : arguments.Services.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        if (caller is not { Identity.IsAuthenticated: true } user)
        {
            return "Only a signed-in user can work with tickets.";
        }

        return await InvokeAsync(arguments, user, cancellationToken);
    }

    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken);

    protected static string Text(AIFunctionArguments arguments, string name)
    {
        if (arguments.TryGetValue(name, out var raw) && raw is JsonElement element &&
            element.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
        {
            return element.GetRawText();
        }

        return arguments.TryGetFirstString(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
    }

    protected static async Task<ContentItem> FindVisibleAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var id = Text(arguments, "ticket");
        var tickets = arguments.Services.GetRequiredService<ITicketService>();
        var ticket = id is null ? null : await tickets.GetAsync(id) ?? await tickets.FindByNumberAsync(id);

        return ticket is not null && await arguments.Services.GetRequiredService<ITicketAccessService>().CanAsync(user, ticket, TicketOperation.ViewAssigned, cancellationToken)
            ? ticket
            : null;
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
        => user.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId ? new PartyRef(PartyKinds.User, userId) : default;
}

/// <summary>
/// Lists the desks, statuses and priorities, so the model can turn names into ids.
/// </summary>
public sealed class ListTicketOptionsTool : TicketAITool
{
    public const string TheName = "listTicketOptions";

    public ListTicketOptionsTool()
         : base(""" "ticket":{"type":"string"},"contentType":{"type":"string"} """)
    {
    }

    public override string Name => TheName;

    public override string Description => "Lists the ticket desks the user may open tickets in, every status (with its category: New, Open, Pending, OnHold, Solved or Closed) and priority, and the categories of tickets (such as Hardware > Laptop), each with the id the other ticket tools take.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var desks = new List<object>();

        foreach (var desk in await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(cancellationToken))
        {
            if (await authorization.AuthorizeAsync(user, TicketsPermissions.ForDesk(TicketOperation.Reply, desk)))
            {
                desks.Add(new { id = desk.ItemId, name = desk.Name });
            }
        }

        var statuses = (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(cancellationToken))
            .OrderBy(status => status.Order)
            .Select(status => new { id = status.ItemId, name = status.Name, category = status.Category.ToString() });
        var priorities = (await services.GetRequiredService<ICatalog<TicketPriority>>().GetAllAsync(cancellationToken))
            .OrderBy(priority => priority.Rank)
            .Select(priority => new { id = priority.ItemId, name = priority.Name });

        var types = services.GetService<IContentDefinitionManager>() is { } definitions
            ? (await definitions.ListTypeDefinitionsAsync()).Where(t => t.Parts.Any(p => p.PartDefinition.Name == TicketsConstants.PartName)).Select(t => t.Name).ToArray()
            : [TicketsConstants.DefaultContentType];
        var type = Text(arguments, "contentType") ?? TicketsConstants.DefaultContentType;
        if (!types.Contains(type, StringComparer.Ordinal))
        {
            return "Choose a ticket content type.";
        }

        var categories = (await services.GetRequiredService<ITicketCategoryService>().ListAsync(type, cancellationToken: cancellationToken))
            .Select(category => new { id = category.Id, name = category.PathText });

        var teams = services.GetService<ITeamManager>() is { } teamManager
            ? (await teamManager.ListTreeAsync(cancellationToken)).Select(t => new { id = t.Team.ItemId, t.Team.Name }).ToArray() : [];
        var views = services.GetService<ICatalog<TicketView>>() is { } catalog
            ? (await TicketChoices.VisibleViewsAsync(services, catalog, user.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken))
                .Select(v => new { id = v.ItemId, v.Name }).ToArray() : [];
        IReadOnlyList<string> actions = [];
        IReadOnlyList<TicketReplyTemplate> templates = [];
        if (Text(arguments, "ticket") != null)
        {
            if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket)
            {
                return "Choose a ticket you can view.";
            }

            var access = services.GetRequiredService<ITicketAccessService>();
            if (services.GetService<ITicketActionSource>() is { } source && await access.CanAsync(user, ticket, TicketOperation.Edit, cancellationToken))
            {
                actions = await source.ListAsync(ticket, cancellationToken);
            }

            if (services.GetService<ITicketReplyTemplateSource>() is { } replies && await access.CanAsync(user, ticket, TicketOperation.Reply, cancellationToken))
            {
                templates = await replies.ListAsync(ticket, cancellationToken);
            }
        }

        var categoryTaxonomyId = services.GetService<IContentDefinitionManager>() is { } typeDefinitions
            ? (await typeDefinitions.GetTypeDefinitionAsync(type))?.Parts.FirstOrDefault(part => part.PartDefinition.Name == TicketsConstants.PartName)?.GetSettings<TicketPartSettings>().CategoryTaxonomyId
            : null;

        return Json(new
        {
            desks, statuses, priorities, categories, categoryTaxonomyId, teams, types, views, actions,
            replyTemplates = templates.Select(t => new { t.Id, t.Name, t.Body, t.StatusId, t.PriorityId, t.TeamId }),
            sorts = Enum.GetNames<TicketSort>(),
        });
    }
}

/// <summary>
/// Finds tickets the user may view.
/// </summary>
public sealed class SearchTicketsTool : TicketAITool
{
    public const string TheName = "searchTickets";

    public SearchTicketsTool()
        : base("""
            "query": { "type": "string", "description": "A ticket number or words of the subject." },
            "status": { "type": "string", "description": "Status categories, comma separated: New, Open, Pending, OnHold, Solved, Closed." },
            "deskId": { "type": "string", "description": "Only this desk's tickets." },
            "assignee": { "type": "string", "description": "'me', 'unassigned' or a user id." },
            "viewId":{"type":"string"},"priorityId":{"type":"string"},"teamId":{"type":"string"},
            "requester":{"type":"string"},"accountId":{"type":"string"},"categoryId":{"type":"string"},
            "dueWithinMinutes":{"type":"integer","minimum":0},"sort":{"type":"string"},"page":{"type":"integer","minimum":1},
            "take": { "type": "integer", "description": "How many to return, at most 25. Defaults to 10." }
            """)
    {
    }

    public override string Name => TheName;

    public override string Description => "Finds the tickets the user may view, latest change first: by number or subject words, status category, desk and assignee. Returns each ticket's id, number, subject, status, priority, people and times.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var take = int.TryParse(Text(arguments, "take"), out var number) ? Math.Clamp(number, 1, 25) : 10;
        var query = new TicketQuery();
        if (Text(arguments, "viewId") is { } viewId)
        {
            var views = await TicketChoices.VisibleViewsAsync(arguments.Services, arguments.Services.GetRequiredService<ICatalog<TicketView>>(),
                user.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken);
            if (views.FirstOrDefault(v => v.ItemId == viewId)?.Query is not { } saved)
            {
                return "Choose a saved view you can access.";
            }

            query = JsonSerializer.SerializeToElement(saved).Deserialize<TicketQuery>();
        }

        var page = 1;
        if (arguments.ContainsKey("page") && (!int.TryParse(Text(arguments, "page"), out page) || page < 1 || page > int.MaxValue / take))
        {
            return "Give a positive page number.";
        }

        query.Skip = (page - 1) * take;
        query.Take = take;
        query.Search = Text(arguments, "query") ?? query.Search;
        query.Assignee = Text(arguments, "assignee") ?? query.Assignee;
        query.AccountId = Text(arguments, "accountId") ?? query.AccountId;
        query.Requester = Text(arguments, "requester") ?? query.Requester;
        query.CategoryId = Text(arguments, "categoryId") ?? query.CategoryId;
        if (Text(arguments, "deskId") is { } deskId)
        {
            query.DeskIds = [deskId];
        }

        if (Text(arguments, "priorityId") is { } priorityId)
        {
            query.PriorityIds = [priorityId];
        }

        if (Text(arguments, "teamId") is { } teamId)
        {
            query.TeamIds = [teamId];
        }

        if (Text(arguments, "status") is { } status)
        {
            query.StatusIds = [];
            query.Categories = [];
            foreach (var value in status.Split(',', StringSplitOptions.TrimEntries))
            {
                if (!Enum.TryParse<TicketStatusCategory>(value, true, out var category) || !Enum.IsDefined(category))
                {
                    return "Choose a known status category.";
                }

                query.Categories.Add(category);
            }
        }

        if (Text(arguments, "sort") is { } order)
        {
            if (!Enum.TryParse<TicketSort>(order, true, out var sort) || !Enum.IsDefined(sort))
            {
                return "Choose a sort from listTicketOptions.";
            }

            query.Sort = sort;
        }

        if (Text(arguments, "dueWithinMinutes") is { } due)
        {
            if (!int.TryParse(due, out var minutes) || minutes < 0)
            {
                return "Give a nonnegative number of minutes.";
            }

            query.DueWithin = TimeSpan.FromMinutes(minutes);
        }

        if (await arguments.Services.GetRequiredService<ITicketAccessService>().ApplyScopeAsync(user, query, cancellationToken) is not { } scoped)
        {
            return "The user may not view any tickets.";
        }

        var (tickets, total) = await arguments.Services.GetRequiredService<ITicketService>().ListAsync(scoped, cancellationToken);

        var named = new List<JsonNode>();

        foreach (var ticket in tickets)
        {
            named.Add(await NamedAsync(arguments.Services, TicketApiModel.From(ticket), cancellationToken));
        }

        return Json(new { total, page, take, tickets = named });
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

    public override string Description => "Reads a ticket the user may view: its values and its latest 20 replies, internal notes and events, newest first.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket)
        {
            return "No ticket the user may view has that id or number.";
        }

        var page = await arguments.Services.GetRequiredService<ITimelineService>().ListAsync(new TimelineQuery
        {
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            IncludeInternal = true,
            Take = 20,
        }, cancellationToken);

        var part = ticket.GetOrCreate<TicketPart>();
        var information = arguments.Services.GetService<ITicketProtectedInformation>();
        var labels = information == null ? [] : await information.ListAsync(ticket.ContentItemId, cancellationToken);
        return Json(new
        {
            ticket = await NamedAsync(arguments.Services, TicketApiModel.From(ticket), cancellationToken),
            fields = await SaveTicketFieldsTool.FieldsAsync(arguments.Services, ticket),
            part.AgreementId,
            rating = part.Satisfaction == null ? null : new { part.Satisfaction.Score, part.Satisfaction.Comment },
            approval = part.Approval == null ? null : new { state = part.Approval.State.ToString(), part.Approval.CurrentStep },
            protectedLabels = labels.Select(label => new { id = label.ItemId, label.Label }),
            entries = page.Entries.Select(entry => TicketApiEntry.From(entry, [], null)),
        });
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
            "contentType":{"type":"string"},"requester":{"type":"string","description":"Existing Kind:Id party."},
            "accountId":{"type":"string"},"conversationId":{"type":"string"},
            "requesterName": { "type": "string", "description": "The requester's name." },
            "requesterEmail": { "type": "string", "description": "The requester's e-mail." }
            """, "subject", "body", "deskId")
    {
    }

    public override string Name => TheName;

    public override string Description => "Opens a ticket on a desk the user may reply in, for the requester named, and returns it with its number.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var desk = Text(arguments, "deskId") is { } deskId ? await services.GetRequiredService<ICatalog<TicketDesk>>().FindByIdAsync(deskId, cancellationToken) : null;

        if (desk is null)
        {
            return "Name a desk from listTicketOptions.";
        }

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, TicketsPermissions.ForDesk(TicketOperation.Reply, desk)))
        {
            return "The user may not open tickets on that desk.";
        }

        var type = Text(arguments, "contentType") ?? TicketsConstants.DefaultContentType;
        var definitions = services.GetService<IContentDefinitionManager>();
        if (definitions != null && (await definitions.GetTypeDefinitionAsync(type))?.Parts.Any(p => p.PartDefinition.Name == TicketsConstants.PartName) != true ||
            definitions == null && type != TicketsConstants.DefaultContentType)
        {
            return "Choose a ticket type from listTicketOptions.";
        }

        var authorization = services.GetRequiredService<IAuthorizationService>();
        var requester = default(PartyRef);
        if (Text(arguments, "requester") is { } reference &&
            (!PartyRef.TryParse(reference, out requester) || requester.IsEmpty ||
             services.GetService<IOptions<PartySourceOptions>>()?.Value.Kinds.TryGetValue(requester.Kind, out var descriptor) != true ||
             descriptor.SearchPermission == null || !await authorization.AuthorizeAsync(user, descriptor.SearchPermission)))
        {
            return "Choose a requester you can access.";
        }

        var accountId = Text(arguments, "accountId");
        if (accountId != null && (await services.GetRequiredService<IContentManager>().GetAsync(accountId, VersionOptions.Latest) is not { } account ||
            !await authorization.AuthorizeAsync(user, CommonPermissions.ViewContent, account)))
        {
            return "Choose an account you can view.";
        }

        var conversationId = Text(arguments, "conversationId");
        if (conversationId != null && (services.GetService<TicketConversationSource>() is not { } conversations ||
            await conversations.GetAsync(user, conversationId, cancellationToken) == null))
        {
            return "Choose a conversation you can read.";
        }

        var name = Text(arguments, "requesterName");
        var email = Text(arguments, "requesterEmail");
        var result = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Ticket = await services.GetRequiredService<IContentManager>().NewAsync(type),
            ContentType = type,
            Requester = requester,
            AccountId = accountId,
            Subject = Text(arguments, "subject"),
            Body = Text(arguments, "body"),
            DeskId = desk.ItemId,
            PriorityId = Text(arguments, "priorityId"),
            CategoryId = Text(arguments, "categoryId"),
            RequesterContact = name is null && email is null ? null : new ContactInfo { Name = name, Email = email },
            Channel = TicketsConstants.Channels.Agent,
            CreatedBy = CallerOf(user),
        }, cancellationToken);

        if (result.Succeeded && conversationId != null)
        {
            var linked = await services.GetRequiredService<ITicketService>().LinkAsync(result.Ticket.ContentItemId,
                new RecordRef(TicketConversationSource.RecordKind, conversationId), TicketLinkKinds.Related,
                TicketActor.User(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity?.Name), cancellationToken);
            if (!linked.Succeeded)
            {
                return Json(new { ticket = TicketApiModel.From(result.Ticket), warning = "The ticket was opened but the conversation could not be linked." });
            }
        }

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
            "replyTemplateId":{"type":"string","description":"Apply the selected template’s permitted status, priority and team changes after the reply. Supply the actual reply in body."},
            "setStatusId": { "type": "string", "description": "A status to move the ticket to with a public reply, from listTicketOptions." }
            """, "ticket", "body")
    {
    }

    public override string Name => TheName;

    public override string Description => "Sends a public reply to the requester of a ticket, or adds an internal note, as the user. A public reply is e-mailed to the requester, so only send one the user asked for.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket)
        {
            return "No ticket the user may view has that id or number.";
        }

        // Never turn an unrecognized visibility value into a public reply.
        var isInternal = false;
        if (arguments.ContainsKey("internal") && !bool.TryParse(Text(arguments, "internal"), out isInternal))
        {
            return "Nothing was posted. Give internal as true for a private note or false for a public reply.";
        }

        if (!await arguments.Services.GetRequiredService<ITicketAccessService>().CanAsync(user, ticket, isInternal ? TicketOperation.Note : TicketOperation.Reply, cancellationToken))
        {
            return isInternal ? "The user may not add notes to this ticket." : "The user may not reply on this ticket.";
        }

        if (!isInternal && Text(arguments, "setStatusId") is not null && !await arguments.Services.GetRequiredService<ITicketAccessService>().CanAsync(user, ticket, TicketOperation.Edit, cancellationToken))
        {
            return "The user may not change this ticket's status.";
        }

        TicketReplyTemplate template = null;
        if (Text(arguments, "replyTemplateId") is { } templateId)
        {
            var source = arguments.Services.GetService<ITicketReplyTemplateSource>();
            if (source == null || (template = await source.FindAsync(templateId, ticket, cancellationToken)) == null)
            {
                return "Choose an available reply template.";
            }
        }

        var result = await arguments.Services.GetRequiredService<ITicketService>().ReplyAsync(ticket.ContentItemId, new TicketReply
        {
            Body = Text(arguments, "body"),
            IsInternal = isInternal,
            Author = CallerOf(user),
            AuthorName = user.Identity?.Name,
            Channel = TicketsConstants.Channels.Agent,
            SetStatusId = isInternal ? null : Text(arguments, "setStatusId"),
        }, cancellationToken);

        if (result.Succeeded && template != null)
        {
            var errors = await TicketChoices.ApplyTemplateAsync(arguments.Services.GetRequiredService<ITicketAccessService>(),
                arguments.Services.GetRequiredService<ITicketService>(), user, result.Ticket ?? ticket, template,
                !isInternal && Text(arguments, "setStatusId") != null,
                TicketActor.User(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity?.Name), cancellationToken);
            if (errors.Count > 0)
            {
                return Json(new { posted = true, ticketId = ticket.ContentItemId, templateErrors = errors });
            }
        }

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
            "deskId":{"type":"string"},"applyCategoryRouting":{"type":"boolean"},
            "impact":{"type":"string"},"urgency":{"type":"string"},"billingType":{"type":"string"},
            "estimatedStart":{"type":"string","description":"Local date and time, yyyy-MM-ddTHH:mm. Empty clears."},
            "estimatedMinutes":{"type":"integer","minimum":1},"agreementId":{"type":"string"},
            "assigneeId": { "type": "string", "description": "The user id, me for the signed-in user, or empty text to unassign." },
            "categoryId": { "type": "string", "description": "The new category, from listTicketOptions; an empty text clears it. Only the category changes." }
            """, "ticket")
    {
    }

    public override string Name => TheName;

    public override string Description => "Changes a ticket's status, priority or category (the user needs to be able to edit it) or its team or assignee (the user needs to be able to assign it). Values left out stay as they are.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket)
        {
            return "No ticket the user may view has that id or number.";
        }

        var access = arguments.Services.GetRequiredService<ITicketAccessService>();
        var assignee = arguments.TryGetFirstString("assigneeId", out var assigneeId) ? assigneeId?.Trim() ?? string.Empty : null;
        if (string.Equals(assignee, "me", StringComparison.OrdinalIgnoreCase))
        {
            assignee = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(assignee))
            {
                return "The signed-in user has no assignment id.";
            }
        }

        var update = new TicketUpdate
        {
            StatusId = Text(arguments, "statusId"),
            PriorityId = Text(arguments, "priorityId"),
            TeamId = arguments.TryGetFirstString("teamId", out var teamId) ? teamId?.Trim() ?? string.Empty : null,
            AssigneeId = assignee,
            CategoryId = arguments.TryGetFirstString("categoryId", out var categoryId) ? categoryId?.Trim() ?? string.Empty : null,
        };

        var services = arguments.Services;
        var part = ticket.GetOrCreate<TicketPart>();
        update.DeskId = Text(arguments, "deskId");
        var route = false;
        if (arguments.ContainsKey("applyCategoryRouting") && !bool.TryParse(Text(arguments, "applyCategoryRouting"), out route))
        {
            return "Give true or false for applyCategoryRouting.";
        }

        if (route)
        {
            var routingCategoryId = update.CategoryId ?? part.CategoryId;
            if (string.IsNullOrEmpty(routingCategoryId) ||
                await services.GetRequiredService<ITicketCategoryService>().FindAsync(ticket.ContentType, routingCategoryId, cancellationToken) is not { } category)
            {
                return "Choose a ticket category before applying its routing.";
            }

            update.PriorityId ??= string.IsNullOrEmpty(category.PriorityId) ? null : category.PriorityId;
            update.TeamId ??= string.IsNullOrEmpty(category.TeamId) ? null : category.TeamId;
            update.DeskId ??= string.IsNullOrEmpty(category.DeskId) ? null : category.DeskId;
        }

        if (update.DeskId != null && (await services.GetRequiredService<ICatalog<TicketDesk>>().FindByIdAsync(update.DeskId, cancellationToken) is not { } desk ||
            !(await access.GetViewScopesAsync(user, cancellationToken)).ContainsKey(desk.ItemId) ||
            !await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, TicketsPermissions.ForDesk(TicketOperation.Edit, desk))))
        {
            return "Choose a destination desk you can view and edit.";
        }

        update.SetPlanning = arguments.Keys.Any(k => k is "impact" or "urgency" or "billingType" or "estimatedStart" or "estimatedMinutes" or "agreementId");
        if (update.SetPlanning)
        {
            if (!Choice("impact", part.Impact, out var impact) || !Choice("urgency", part.Urgency, out var urgency) ||
                !Choice("billingType", part.BillingType, out var billing))
            {
                return "Check the impact, urgency and billing type.";
            }

            update.Impact = impact;
            update.Urgency = urgency;
            update.BillingType = billing;
            update.EstimatedMinutes = part.EstimatedMinutes;
            update.EstimatedStartUtc = part.EstimatedStartUtc;
            update.AgreementId = arguments.ContainsKey("agreementId") ? Text(arguments, "agreementId") ?? string.Empty : null;
            if (arguments.ContainsKey("estimatedMinutes"))
            {
                if (!int.TryParse(Text(arguments, "estimatedMinutes"), out var minutes) || minutes < 1)
                {
                    return "Supply a positive estimate in minutes.";
                }

                update.EstimatedMinutes = minutes;
            }

            if (arguments.ContainsKey("estimatedStart"))
            {
                update.EstimatedStartUtc = null;
                if (Text(arguments, "estimatedStart") is { } start)
                {
                    if (!DateTime.TryParseExact(start, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
                    {
                        return "Give a local estimated start as yyyy-MM-ddTHH:mm.";
                    }

                    update.EstimatedStartUtc = await services.GetRequiredService<ILocalClock>().ToUtcLenientAsync(local);
                }
            }
        }

        bool Choice<T>(string key, T? previous, out T? value) where T : struct, Enum
        {
            value = previous;
            if (!arguments.ContainsKey(key))
            {
                return true;
            }

            value = null;
            if (Text(arguments, key) is not { } text)
            {
                return true;
            }

            if (!Enum.TryParse<T>(text, true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return false;
            }

            value = parsed;
            return true;
        }

        if ((route || update.SetPlanning || update.DeskId != null || update.StatusId is not null || update.PriorityId is not null || update.CategoryId is not null) && !await access.CanAsync(user, ticket, TicketOperation.Edit, cancellationToken))
        {
            return "The user may not change this ticket's status, priority or category.";
        }

        if ((update.TeamId is not null || update.AssigneeId is not null) && !await access.CanAsync(user, ticket, TicketOperation.Assign, cancellationToken))
        {
            return "The user may not assign this ticket.";
        }

        var result = await arguments.Services.GetRequiredService<ITicketService>().UpdateAsync(
            ticket.ContentItemId,
            update,
            TicketActor.User(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity?.Name),
            cancellationToken);

        return result.Succeeded
            ? Json(TicketApiModel.From(result.Ticket ?? ticket))
            : "Nothing changed: " + string.Join(" ", result.Errors);
    }
}
