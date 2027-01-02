using System.Globalization;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.AI.Calls;

/// <summary>
/// Describes the calls that save, start, pause, resume, run or cancel a recurring invoice plan, with what it bills now.
/// </summary>
internal sealed class RecurringPlanCallDescriber : IAIToolCallDescriber
{
    private readonly IRecurringPlanManager _plans;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecurringPlanCallDescriber"/> class.
    /// </summary>
    /// <param name="plans">The recurring plans.</param>
    /// <param name="localClock">The clock of the site's time zone.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecurringPlanCallDescriber(
        IRecurringPlanManager plans,
        ILocalClock localClock,
        IStringLocalizer<RecurringPlanCallDescriber> stringLocalizer)
    {
        _plans = plans;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var planId = AIModuleTools.ReadString(arguments, "planId");

        if (planId is null)
        {
            return toolName switch
            {
                SaveRecurringInvoicePlanTool.TheName => S["Save a new recurring invoice plan, '{0}', as a draft. It bills nothing until it is started.", AIModuleTools.ReadString(arguments, "name")],
                RunRecurringPlanNowTool.TheName => await DescribeRunAsync(arguments.Services, plan: null, cancellationToken),
                _ => S["This will be refused: the call names no recurring plan."],
            };
        }

        if (await _plans.FindByIdAsync(planId, cancellationToken) is not { } plan)
        {
            return S["This will be refused: no recurring plan has the id '{0}'.", planId];
        }

        var name = plan.Name;
        var customer = InvoiceCallText.Customer(plan.BillTo);

        if (toolName != RunRecurringPlanNowTool.TheName && RecurringPlanCommandToolBase.IsManagedElsewhere(arguments.Services, plan))
        {
            return S["This will be refused: the recurring plan '{0}' belongs to another record, such as an agreement, and is changed there.", name];
        }

        switch (toolName)
        {
            case SaveRecurringInvoicePlanTool.TheName:
                return plan.Status is RecurringPlanStatus.Draft or RecurringPlanStatus.Paused
                    ? S["Change the recurring plan '{0}' of {1}, which bills nothing until it is started or resumed.", name, customer]
                    : S["This will be refused: the recurring plan '{0}' is not a draft and not paused, so it can't be changed.", name];

            case CancelRecurringPlanTool.TheName:
                return S["Cancel the recurring plan '{0}' of {1} for good. It makes no more invoices, and the ones it made are still owed.", name, customer];

            case RunRecurringPlanNowTool.TheName:
                return await DescribeRunAsync(arguments.Services, plan, cancellationToken);

            case ActivateRecurringPlanTool.TheName:
                return await DescribeStartAsync(arguments.Services, plan, RecurringPlanPreviews.Activate, cancellationToken);
        }

        return AIModuleTools.ReadString(arguments, "action")?.ToLowerInvariant() switch
        {
            "pause" => S["Pause the recurring plan '{0}' of {1}, so invoices due while it is paused are skipped.", name, customer],
            "resume" => await DescribeStartAsync(arguments.Services, plan, RecurringPlanPreviews.Resume, cancellationToken),
            _ => null,
        };
    }

    private async Task<string> DescribeStartAsync(IServiceProvider services, RecurringPlan plan, string action, CancellationToken cancellationToken)
    {
        if (RecurringPlanPreviews.Refuse(plan, action) is not null)
        {
            return action == RecurringPlanPreviews.Activate
                ? S["This will be refused: the recurring plan '{0}' is not a draft, so it can't be started.", plan.Name]
                : S["This will be refused: the recurring plan '{0}' is not paused, so it can't be resumed.", plan.Name];
        }

        var preview = await PreviewAsync(services, plan.ItemId, action, cancellationToken);

        if (preview is null || preview.Problem is not null)
        {
            return null;
        }

        var customer = InvoiceCallText.Customer(plan.BillTo);
        var start = action == RecurringPlanPreviews.Activate
            ? S["Start to bill {1} with the recurring plan '{0}'.", plan.Name, customer]
            : S["Start to bill {1} again with the recurring plan '{0}'.", plan.Name, customer];

        if (preview.Due.Concat(preview.Next is { } next ? [next] : []).FirstOrDefault() is not { } first)
        {
            return $"{start.Value} {S["Its schedule has no run left."].Value}";
        }

        var date = first.Occurrence.ToString("d", CultureInfo.CurrentCulture);
        var runs = first.Invoice is { } invoice
            ? S["Its first run, on {0}, bills {1}. Each run {2}, and nobody is asked again.", date, AIToolCallText.Money(invoice.Totals?.Total ?? 0m, invoice.Currency), DescribeMode(plan.Mode)]
            : S["Its first run is on {0}. Each run {1}, and nobody is asked again.", date, DescribeMode(plan.Mode)];

        return $"{start.Value} {runs.Value}";
    }

    private async Task<string> DescribeRunAsync(IServiceProvider services, RecurringPlan plan, CancellationToken cancellationToken)
    {
        if (plan is not null && RecurringPlanPreviews.Refuse(plan, RecurringPlanPreviews.Run) is not null)
        {
            return S["This will be refused: the recurring plan '{0}' is not active, so it makes no invoices.", plan.Name];
        }

        var today = await TodayAsync();

        // In a scope of its own, as the tool: what is worked out here is saved nowhere.
        await using var scope = services.CreateAsyncScope();
        IReadOnlyList<RecurringPlan> due;
        var more = false;

        if (plan is null)
        {
            (due, more, _) = await RunRecurringPlanNowTool.ListDueAsync(scope.ServiceProvider, today, cancellationToken);
        }
        else
        {
            due = plan.NextRunDate <= today ? [await scope.ServiceProvider.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(plan.ItemId, cancellationToken)] : [];
        }

        var invoices = (await RecurringPlanPreviews.ReadAsync(scope.ServiceProvider, RecurringPlanPreviews.Run, due, today, cancellationToken))
            .Where(preview => preview.Problem is null)
            .SelectMany(preview => preview.Due)
            .Where(run => run.Invoice is not null)
            .Select(run => run.Invoice)
            .ToArray();

        if (invoices.Length == 0)
        {
            return S["No recurring invoice is due now, so nothing will be billed."];
        }

        var totals = string.Join(", ", invoices.GroupBy(invoice => invoice.Currency).Select(group => AIToolCallText.Money(group.Sum(invoice => invoice.Totals?.Total ?? 0m), group.Key)));
        var customers = AIToolCallText.Names(invoices.Select(invoice => InvoiceCallText.Customer(invoice.BillTo)));
        var text = S.Plural(invoices.Length, "Make the 1 recurring invoice that is due for {2}: {1}.", "Make the {0} recurring invoices that are due for {2}: {1} in all.", totals, customers).Value;

        return more ? $"{text} {S["More plans are due after these."]}" : text;
    }

    private async Task<RecurringPlanPreview> PreviewAsync(IServiceProvider services, string planId, string action, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, cancellationToken) is { } plan
            ? (await RecurringPlanPreviews.ReadAsync(scope.ServiceProvider, action, [plan], await TodayAsync(), cancellationToken))[0]
            : null;
    }

    private async Task<DateOnly> TodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

    private string DescribeMode(RecurringPlanMode mode)
        => mode switch
        {
            RecurringPlanMode.Issue => S["issues an invoice"],
            RecurringPlanMode.IssueAndSend => S["issues and e-mails an invoice"],
            RecurringPlanMode.IssueAndCharge => S["issues an invoice and charges the customer's saved payment method"],
            _ => S["makes a draft invoice"],
        };
}
