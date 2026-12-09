using System.Security.Claims;

using CrestApps.Core.AI.Extensions;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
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

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Deletes a ticket by number or id, including its timeline and timers.
/// </summary>
public sealed class DeleteTicketTool : TicketAITool
{
    public const string TheName = "deleteTicket";

    public DeleteTicketTool()
        : base(""" "ticket": {"type": "string"}""", "ticket")
    {
    }

    public override string Name => TheName;

    public override string Description => "Deletes a ticket by number or id, including its timeline and timers.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<ITicketAccessService>();
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket ||
            !await access.CanAsync(user, ticket, TicketOperation.Delete, cancellationToken))
        {
            return "No matching ticket is available for this operation.";
        }

        var result = await services.GetRequiredService<ITicketService>().DeleteAsync(ticket.ContentItemId, cancellationToken);
        return result.Succeeded ? "Ticket deleted." : string.Join(" ", result.Errors);
    }
}

/// <summary>
/// Merges the source ticket into the ticket identified by intoNumber. The source closes.
/// </summary>
public sealed class MergeTicketsTool : TicketAITool
{
    public const string TheName = "mergeTickets";

    public MergeTicketsTool()
        : base(""" "ticket": {"type": "string"}, "intoNumber": {"type": "string"}""", "ticket", "intoNumber")
    {
    }

    public override string Name => TheName;

    public override string Description => "Merges the source ticket into the ticket identified by intoNumber. The source closes.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<ITicketAccessService>();
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket ||
            !await access.CanAsync(user, ticket, TicketOperation.Merge, cancellationToken))
        {
            return "No matching ticket is available for this operation.";
        }

        var tickets = services.GetRequiredService<ITicketService>();
        if (Text(arguments, "intoNumber") is not { } number ||
            await tickets.FindByNumberAsync(number) is not { } target || target.ContentItemId == ticket.ContentItemId ||
            !await access.CanAsync(user, target, TicketOperation.Merge, cancellationToken))
        {
            return "Choose another ticket you may merge into.";
        }

        var result = await tickets.MergeAsync(ticket.ContentItemId, target.ContentItemId, TicketActor.User(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity?.Name), cancellationToken);
        return result.Succeeded ? "Tickets merged." : string.Join(" ", result.Errors);
    }
}

/// <summary>
/// Starts a named action offered on the ticket. Its workflow may send messages.
/// </summary>
public sealed class RunTicketActionTool : TicketAITool
{
    public const string TheName = "runTicketAction";

    public RunTicketActionTool()
        : base(""" "ticket": {"type": "string"}, "actionName": {"type": "string"}""", "ticket", "actionName")
    {
    }

    public override string Name => TheName;

    public override string Description => "Starts a named action offered on the ticket. Its workflow may send messages.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<ITicketAccessService>();
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket ||
            !await access.CanAsync(user, ticket, TicketOperation.Edit, cancellationToken))
        {
            return "No matching ticket is available for this operation.";
        }

        return Text(arguments, "actionName") is { } name &&
            services.GetService<ITicketActionSource>() is { } actions &&
            await actions.RequestAsync(ticket, name, cancellationToken)
            ? "Action started."
            : "That action is unavailable.";
    }
}

/// <summary>
/// Removes a protected item by id without revealing its value.
/// </summary>
public sealed class RemoveTicketProtectedInformationTool : TicketAITool
{
    public const string TheName = "removeTicketProtectedInformation";

    public RemoveTicketProtectedInformationTool()
        : base(""" "ticket": {"type": "string"}, "itemId": {"type": "string"}""", "ticket", "itemId")
    {
    }

    public override string Name => TheName;

    public override string Description => "Removes a protected item by id without revealing its value.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<ITicketAccessService>();
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket ||
            !await access.CanAsync(user, ticket, TicketOperation.ViewProtected, cancellationToken))
        {
            return "No matching ticket is available for this operation.";
        }

        if (Text(arguments, "itemId") is not { } id || services.GetService<ITicketProtectedInformation>() is not { } information)
        {
            return "The protected item is unavailable.";
        }

        return await information.RemoveAsync(ticket.ContentItemId, id, TicketActor.User(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity?.Name), cancellationToken: cancellationToken)
            ? "Protected item removed."
            : "The protected item is unavailable.";
    }
}
