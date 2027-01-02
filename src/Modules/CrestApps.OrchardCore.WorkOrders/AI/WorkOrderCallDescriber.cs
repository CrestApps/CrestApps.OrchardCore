using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.WorkOrders.Core;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.WorkOrders.AI;

/// <summary>
/// Says which work order a call ends, and which service agreement it saves, runs or deletes, before a person allows it.
/// </summary>
internal sealed class WorkOrderCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkOrderCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkOrderCallDescriber(IStringLocalizer<WorkOrderCallDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
        // The permission the access rule asks for opens every work order and every agreement.
        => toolName switch
        {
            CloseWorkOrderTool.ToolName => await DescribeCloseAsync(arguments, cancellationToken),
            CompleteWorkOrderTool.ToolName => await DescribeCompleteAsync(arguments, cancellationToken),
            SaveServiceAgreementTool.ToolName or RunServiceAgreementTool.ToolName or DeleteServiceAgreementTool.ToolName => await DescribeAgreementAsync(toolName, arguments, cancellationToken),
            _ => null,
        };

    private async Task<string> DescribeCloseAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var workOrder = await WorkOrderToolSupport.FindWorkOrderAsync(arguments.Services, WorkOrderToolSupport.Read(arguments, "number"), cancellationToken);

        if (workOrder is null)
        {
            return S["This will be refused: no work order has the number given."];
        }

        var canceled = string.Equals(WorkOrderToolSupport.Read(arguments, "action"), "Cancel", StringComparison.OrdinalIgnoreCase);

        if (!canceled && !string.Equals(WorkOrderToolSupport.Read(arguments, "action"), "Close", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!WorkOrderStatusRules.CanMove(workOrder.Status, canceled ? WorkOrderStatus.Canceled : WorkOrderStatus.Closed))
        {
            return canceled
                ? S["This will be refused: work order {0} can't be canceled as it stands.", NameOf(workOrder)]
                : S["This will be refused: work order {0} can't be closed as it stands.", NameOf(workOrder)];
        }

        if (canceled && WorkOrderToolSupport.Read(arguments, "reason") is null)
        {
            return S["This will be refused: no reason is given to cancel work order {0}.", NameOf(workOrder)];
        }

        return canceled
            ? S["Cancel work order {0}. It can't be opened again.", NameOf(workOrder)]
            : S["Close work order {0}. It can't be changed after that.", NameOf(workOrder)];
    }

    private async Task<string> DescribeCompleteAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var workOrder = await WorkOrderToolSupport.FindWorkOrderAsync(arguments.Services, WorkOrderToolSupport.Read(arguments, "number"), cancellationToken);

        if (workOrder is null)
        {
            return S["This will be refused: no work order has the number given."];
        }

        if (!WorkOrderStatusRules.CanMove(workOrder.Status, WorkOrderStatus.Completed))
        {
            return S["This will be refused: work order {0} is not in progress.", NameOf(workOrder)];
        }

        var type = string.IsNullOrEmpty(workOrder.TypeId) ? null : await arguments.Services.GetRequiredService<WorkOrderSettingManager<WorkOrderType>>().FindByIdAsync(workOrder.TypeId, cancellationToken);
        var billable = type is not null && (type.BillingMode != WorkOrderBillingMode.NotBillable || workOrder.AgreedPrice is not null);
        var amount = billable ? WorkOrderService.BillableAmount(workOrder, type) : 0m;

        return amount > 0 && string.IsNullOrEmpty(workOrder.InvoiceTransactionId) && arguments.Services.GetRequiredService<WorkOrderService>().Bills
            ? S["Complete work order {0} and bill {1} for it.", NameOf(workOrder), AIToolCallText.Money(amount, WorkOrderService.CurrencyOf(workOrder, type))]
            : S["Complete work order {0}. Nothing is billed for it.", NameOf(workOrder)];
    }

    private async Task<string> DescribeAgreementAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var reference = WorkOrderToolSupport.Read(arguments, "agreement");

        if (toolName == SaveServiceAgreementTool.ToolName && reference is null)
        {
            return WorkOrderToolSupport.Read(arguments, "name") is { } name
                ? S["Create the service agreement '{0}'.", name]
                : S["This will be refused: a new service agreement needs a name."];
        }

        var agreement = await WorkOrderToolSupport.FindAgreementAsync(arguments.Services, reference, cancellationToken);

        if (agreement is null)
        {
            return S["This will be refused: no service agreement has the number or id '{0}'.", reference];
        }

        var title = $"{agreement.Number} '{agreement.Name}'";

        if (toolName == RunServiceAgreementTool.ToolName)
        {
            return agreement.Status == AgreementStatus.Active
                ? S["Make the work orders that are due for service agreement {0}.", title]
                : S["This will be refused: service agreement {0} is not active.", title];
        }

        if (toolName == DeleteServiceAgreementTool.ToolName)
        {
            return AgreementEditorRules.CanDelete(agreement)
                ? S["Delete the draft service agreement {0}. This can't be undone.", title]
                : S["This will be refused: service agreement {0} is not a draft.", title];
        }

        if (!WorkOrderToolSupport.TryParseEnum<AgreementStatus>(WorkOrderToolSupport.Read(arguments, "status"), out var status) || status == agreement.Status)
        {
            return S["Change service agreement {0}.", title];
        }

        return status switch
        {
            AgreementStatus.Active => S["Change service agreement {0} and make it active. Its work orders are made from then on.", title],
            AgreementStatus.Paused => S["Change service agreement {0} and pause it. No more work orders are made until it is active again.", title],
            AgreementStatus.Canceled => S["Cancel service agreement {0}. No more work orders are made for it.", title],
            _ => S["Change service agreement {0} and its status.", title],
        };
    }

    private static string NameOf(WorkOrder workOrder)
        => string.IsNullOrWhiteSpace(workOrder.Summary) ? workOrder.Number : $"{workOrder.Number} '{workOrder.Summary}'";
}
