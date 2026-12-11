using System.Security.Claims;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.WorkOrders;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Creates a work order from a ticket and links it. Supply the work order type id and optional priority.
/// </summary>
public sealed class CreateWorkOrderFromTicketTool : TicketAITool
{
    public const string TheName = "createWorkOrderFromTicket";

    public CreateWorkOrderFromTicketTool()
        : base(""" "ticket": {"type": "string"}, "typeId": {"type": "string"}, "priority": {"type": "string"}""", "ticket", "typeId")
    {
    }

    public override string Name => TheName;

    public override string Description => "Creates a work order from a ticket and links it. Supply the work order type id and optional priority.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, WorkOrdersPermissions.ManageWorkOrders) ||
            await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket ||
            !await services.GetRequiredService<ITicketAccessService>().CanAsync(user, ticket, TicketOperation.Edit, cancellationToken) ||
            Text(arguments, "typeId") is not { } typeId)
        {
            return "Choose an editable ticket and a work order type you can manage.";
        }

        WorkOrderPriority? priority = null;
        if (Text(arguments, "priority") is { } text)
        {
            if (!Enum.TryParse<WorkOrderPriority>(text, true, out var value) || !Enum.IsDefined(value))
            {
                return "Choose a work order priority: " + string.Join(", ", Enum.GetNames<WorkOrderPriority>());
            }

            priority = value;
        }

        var actor = TicketActor.User(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity.Name);
        var result = await services.GetRequiredService<TicketWorkOrders>().CreateAsync(ticket.ContentItemId, typeId, priority, actor, cancellationToken);
        return result.WorkOrder is null
            ? string.Join(" ", result.Errors)
            : Json(new { result.WorkOrder.Number, linked = result.Succeeded, result.Errors });
    }
}
