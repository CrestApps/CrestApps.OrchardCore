using System.Security.Claims;

using CrestApps.Core.AI.Extensions;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Portal;
using CrestApps.OrchardCore.Tickets.Categories;
using OrchardCore.ContentManagement.Metadata;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Lists your support requests by page. Account administrators can request the organization list.
/// </summary>
public sealed class ListMyTicketRequestsTool : TicketAITool
{
    public const string TheName = "listMyTicketRequests";

    public ListMyTicketRequestsTool()
        : base(""" "organization": {"type": "boolean"}, "page": {"type": "integer"}""")
    {
    }

    public override string Name => TheName;

    public override string Description => "Lists your support requests by page. Account administrators can request the organization list.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<TicketPortalAccess>();
        if (await access.GetViewerAsync(user, cancellationToken) is not { } viewer)
        {
            return "Sign in as a requester to use the support portal.";
        }

        var organization = bool.TryParse(Text(arguments, "organization"), out var all) && all;
        if (organization && string.IsNullOrEmpty(viewer.AdminAccountId))
        {
            return "Account administration access is required.";
        }

        var page = int.TryParse(Text(arguments, "page"), out var value) ? Math.Clamp(value, 1, int.MaxValue / 20) : 1;
        var (items, total) = await access.ListAsync(viewer, organization, (page - 1) * 20, 20, cancellationToken);
        var statuses = (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(cancellationToken)).ToDictionary(status => status.ItemId);
        var localClock = services.GetRequiredService<ILocalClock>();
        var requests = new List<object>();

        foreach (var item in items)
        {
            requests.Add(new
            {
                item.GetOrCreate<TicketPart>().Number,
                subject = item.DisplayText,
                status = TicketPortalRules.StatusLabel(statuses, item.GetOrCreate<TicketPart>()),
                created = await AIModuleTools.ToLocalAsync(localClock, item.CreatedUtc),
            });
        }

        return Json(new { total, page, requests });
    }
}

/// <summary>
/// Reads a support request and its latest public replies by request number.
/// </summary>
public sealed class GetMyTicketRequestTool : TicketAITool
{
    public const string TheName = "getMyTicketRequest";

    public GetMyTicketRequestTool()
        : base(""" "number": {"type": "string"}""", "number")
    {
    }

    public override string Name => TheName;

    public override string Description => "Reads a support request and its latest public replies by request number.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<TicketPortalAccess>();
        if (await access.GetViewerAsync(user, cancellationToken) is not { } viewer)
        {
            return "Sign in as a requester to use the support portal.";
        }

        var tickets = services.GetRequiredService<ITicketService>();
        if (Text(arguments, "number") is not { } number ||
            await tickets.FindByNumberAsync(number) is not { } ticket ||
            !await access.CanSeeAsync(viewer, ticket, cancellationToken))
        {
            return "Request unavailable.";
        }

        var thread = await services.GetRequiredService<ITimelineService>().ListAsync(new TimelineQuery
        {
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            Kinds = [TicketsConstants.EntryKinds.Reply],
            IncludeInternal = false,
            Take = 50,
        }, cancellationToken);
        var statuses = (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(cancellationToken)).ToDictionary(status => status.ItemId);
        var localClock = services.GetRequiredService<ILocalClock>();
        var replies = new List<object>();

        foreach (var entry in thread.Entries.Where(entry => entry.Visibility == TimelineVisibility.Public && entry.RedactedUtc is null).OrderBy(entry => entry.CreatedUtc))
        {
            replies.Add(new { created = await AIModuleTools.ToLocalAsync(localClock, entry.CreatedUtc), entry.AuthorName, entry.Body });
        }

        return Json(new
        {
            number,
            subject = ticket.DisplayText,
            status = TicketPortalRules.StatusLabel(statuses, ticket.GetOrCreate<TicketPart>()),
            replies,
        });
    }
}

/// <summary>
/// Sends your public reply. A closed request may open a follow-up.
/// </summary>
public sealed class ReplyToMyTicketRequestTool : TicketAITool
{
    public const string TheName = "replyToMyTicketRequest";

    public ReplyToMyTicketRequestTool()
        : base(""" "number": {"type": "string"}, "body": {"type": "string"}""", "number", "body")
    {
    }

    public override string Name => TheName;

    public override string Description => "Sends your public reply. A closed request may open a follow-up.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<TicketPortalAccess>();
        if (await access.GetViewerAsync(user, cancellationToken) is not { } viewer)
        {
            return "Sign in as a requester to use the support portal.";
        }

        var tickets = services.GetRequiredService<ITicketService>();
        if (Text(arguments, "number") is not { } number ||
            await tickets.FindByNumberAsync(number) is not { } ticket ||
            !await access.CanSeeAsync(viewer, ticket, cancellationToken))
        {
            return "Request unavailable.";
        }

        if (Text(arguments, "body") is not { } body)
        {
            return "Enter a reply.";
        }

        var result = await tickets.ReplyAsync(ticket.ContentItemId, new TicketReply
        {
            Body = body,
            FromRequester = true,
            Author = viewer.Party,
            AuthorName = viewer.UserName,
            Channel = TicketsConstants.Channels.Portal,
        }, cancellationToken);

        return result.Succeeded ? Json(new { (result.Ticket ?? ticket).GetOrCreate<TicketPart>().Number }) : string.Join(" ", result.Errors);
    }
}

/// <summary>
/// Rates your own solved support request with a score and optional comment.
/// </summary>
public sealed class RateMyTicketRequestTool : TicketAITool
{
    public const string TheName = "rateMyTicketRequest";

    public RateMyTicketRequestTool()
        : base(""" "number": {"type": "string"}, "score": {"type": "integer"}, "comment": {"type": "string"}""", "number", "score")
    {
    }

    public override string Name => TheName;

    public override string Description => "Rates your own solved support request with a score and optional comment.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<TicketPortalAccess>();
        if (await access.GetViewerAsync(user, cancellationToken) is not { } viewer)
        {
            return "Sign in as a requester to use the support portal.";
        }

        var tickets = services.GetRequiredService<ITicketService>();
        if (Text(arguments, "number") is not { } number ||
            await tickets.FindByNumberAsync(number) is not { } ticket ||
            !await access.CanSeeAsync(viewer, ticket, cancellationToken))
        {
            return "Request unavailable.";
        }

        if (ticket.GetOrCreate<TicketPart>().Requester != viewer.Party || !int.TryParse(Text(arguments, "score"), out var score))
        {
            return "Only the requester may submit a score.";
        }

        var result = await tickets.RateAsync(ticket.ContentItemId, score, Text(arguments, "comment"), cancellationToken);
        return result.Succeeded ? "Rating saved." : string.Join(" ", result.Errors);
    }
}

/// <summary>
/// Opens a support request as you. Omit the desk or type to list available choices.
/// </summary>
public sealed class OpenMyTicketRequestTool : TicketAITool
{
    public const string TheName = "openMyTicketRequest";

    public OpenMyTicketRequestTool()
        : base(""" "deskId": {"type": "string", "description": "The desk, from the choices this tool returns without one."}, "contentType": {"type": "string", "description": "The request type, one of the desk's types."}, "subject": {"type": "string", "description": "A short summary of the request."}, "body": {"type": "string", "description": "What the requester needs, in their words."}, "categoryId": {"type": "string", "description": "Only an id this tool returned under choices. Leave it out otherwise."}""")
    {
    }

    public override string Name => TheName;

    public override string Description => "Opens a support request as you. Omit the desk or type to list available choices.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<TicketPortalAccess>();
        if (await access.GetViewerAsync(user, cancellationToken) is not { } viewer)
        {
            return "Sign in as a requester to use the support portal.";
        }

        var desks = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(cancellationToken))
            .Where(desk => TicketPortalAccess.Offers(desk, viewer.IsStaff)).ToArray();
        var types = (await services.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => part.PartDefinition.Name == TicketsConstants.PartName &&
                part.GetSettings<TicketPartSettings>().CustomerSubmittable)).ToArray();
        if (Text(arguments, "deskId") is not { } deskId || Text(arguments, "contentType") is not { } contentType)
        {
            var choices = desks
                .Select(desk => new { deskId = desk.ItemId, desk.Name, types = types.Where(type => TicketPortalRules.Takes(desk, type.Name)).Select(type => type.Name).ToArray() })
                .Where(desk => desk.types.Length > 0)
                .ToArray();

            return choices.Length > 0
                ? Json(choices)
                : "No request was opened: this site takes no requests from the portal yet. An administrator turns on 'Customers can submit it' in the Ticket part settings of a ticket type, and needs a desk that serves customers and takes the type.";
        }

        var desk = desks.FirstOrDefault(item => item.ItemId == deskId);
        var type = types.FirstOrDefault(item => item.Name == contentType);
        if (desk is null || type is null || !TicketPortalRules.Takes(desk, contentType) ||
            Text(arguments, "subject") is not { } subject || Text(arguments, "body") is not { } body)
        {
            return "Choose an available desk and type and supply a subject and description.";
        }

        var settings = type.Parts.First(part => part.PartDefinition.Name == TicketsConstants.PartName).GetSettings<TicketPartSettings>();
        var categories = services.GetRequiredService<ITicketCategoryService>();
        var item = await services.GetRequiredService<IContentManager>().NewAsync(contentType);
        var categoryId = Text(arguments, "categoryId");
        var category = await TicketCategoryForm.ApplyAsync(categories, item, categoryId, customersOnly: true);
        if (category is null && (categoryId is not null || settings.CategoryRequired))
        {
            var choices = TicketCategoryForm.Items(await categories.ListAsync(contentType, customersOnly: true, cancellationToken: cancellationToken), settings.CategoryLeavesOnly);

            // With no category to choose, one the model made up must not stop the request: it is opened without one.
            if (choices.Count > 0)
            {
                return Json(new { error = "Choose a category.", choices });
            }
        }

        item.DisplayText = subject;
        var validation = await services.GetRequiredService<IContentManager>().ValidateAsync(item);
        if (!validation.Succeeded)
        {
            return "This request needs additional information. Complete the request form in the support portal.";
        }

        var result = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Ticket = item,
            ContentType = contentType,
            Subject = subject,
            Body = body,
            DeskId = deskId,
            DeskIsSuggestion = true,
            CategoryId = category?.Id,
            Requester = viewer.Party,
            AccountId = desk.Audience == TicketDeskAudience.Customers ? viewer.MemberAccountId : null,
            Channel = TicketsConstants.Channels.Portal,
            CreatedBy = viewer.Party,
        }, cancellationToken);

        return result.Succeeded ? Json(new { result.Ticket.GetOrCreate<TicketPart>().Number }) : string.Join(" ", result.Errors);
    }
}
