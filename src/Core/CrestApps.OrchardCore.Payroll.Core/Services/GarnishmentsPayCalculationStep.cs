using System.Globalization;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Garnishments: each of the person's orders in effect takes what it asks, the lowest priority number first, within the
/// limit of its kind on disposable earnings (gross pay less the employee's taxes): support orders share their own
/// percent; a tax levy takes what is left above its exempt amount; a bankruptcy order takes its amount; every other
/// order shares the creditor limit, the smaller of its percent and what is left above the protected weekly amount, less
/// what the orders before it took. What a limit holds back is a warning; an order with a total owed stops at it.
/// </summary>
public sealed class GarnishmentsPayCalculationStep : IPayCalculationStep
{
    private readonly IGarnishmentLimitManager _limits;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="GarnishmentsPayCalculationStep"/> class.
    /// </summary>
    /// <param name="limits">The limits of each kind of order.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public GarnishmentsPayCalculationStep(IGarnishmentLimitManager limits, IStringLocalizer<GarnishmentsPayCalculationStep> stringLocalizer)
    {
        _limits = limits;
        S = stringLocalizer;
    }

    /// <summary>
    /// The order of the step: after the deductions that are a percent of disposable earnings, before the net check.
    /// </summary>
    public const int StepOrder = PayCalculationOrder.Garnishments + 50;

    /// <inheritdoc />
    public int Order => StepOrder;

    /// <inheritdoc />
    public async Task ExecuteAsync(PayCalculationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var orders = context.Garnishments
            .Where(order => order.AppliesOn(context.PayDate))
            .OrderBy(order => order.Priority)
            .ThenBy(order => order.ReceivedDate)
            .ThenBy(order => order.CreatedUtc)
            .ToList();

        if (orders.Count == 0)
        {
            return;
        }

        var disposable = Math.Max(0, context.Gross - context.Lines.Where(line => line.Type == PayLineType.Tax && line.Payer == PayLinePayer.Employee).Sum(line => line.Amount));
        var weeks = 52m / PayCalculator.PeriodsPerYear(context.Schedule?.Frequency ?? PayFrequency.Biweekly);
        var supportTaken = 0m;
        var taken = 0m;

        foreach (var order in orders)
        {
            if (context.Code(order.PayCodeId) is not { } code)
            {
                context.Warnings.Add(S["The garnishment {0} names a pay code that is not there: nothing was withheld.", order.CaseNumber ?? order.ItemId]);

                continue;
            }

            var wanted = (order.Amount ?? 0) + (order.Percent is { } percent ? disposable * percent / 100m : 0);

            if (order.Remaining is { } remaining)
            {
                wanted = Math.Min(wanted, remaining);
            }

            var supportPercent = order.LimitPercent;

            // An order saved without a limit gets the lowest one of its kind, as if the person supported someone else.
            if (order.Type == GarnishmentType.Support && supportPercent is null)
            {
                supportPercent = (await _limits.FindForAsync(order, cancellationToken))?.PercentFor(otherDependents: true, arrearsOver12Weeks: false);

                if (supportPercent is null)
                {
                    context.Blockers.Add(new PayBlocker("GarnishmentLimit", S["The garnishment {0} has no limit and none of its kind is on record. Add one on the 'Garnishment limits' page.", order.CaseNumber ?? code.Name]));

                    continue;
                }
            }

            var limit = Limit(order, supportPercent, disposable, weeks, supportTaken, taken);
            var amount = context.Round(Math.Max(0, Math.Min(wanted, Math.Min(limit, disposable - taken))));

            if (amount < context.Round(wanted))
            {
                context.Warnings.Add(S["The garnishment {0} asked for {1} and was limited to {2}, the most its kind may take from this pay.", order.CaseNumber ?? code.Name, context.Round(wanted).ToString("0.00", CultureInfo.InvariantCulture), amount.ToString("0.00", CultureInfo.InvariantCulture)]);
            }

            if (amount <= 0)
            {
                continue;
            }

            context.Lines.Add(new PayStatementLine
            {
                Type = PayLineType.Deduction,
                PayCodeId = code.ItemId,
                Description = string.IsNullOrEmpty(order.CaseNumber) ? code.Name : $"{code.Name} {order.CaseNumber}",
                Payer = PayLinePayer.Employee,
                Amount = amount,
                GarnishmentOrderId = order.ItemId,
            });

            taken += amount;

            if (order.Type == GarnishmentType.Support)
            {
                supportTaken += amount;
            }
        }
    }

    /// <summary>
    /// Gets the most an order may take from a pay, before the disposable earnings left.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="supportPercent">The percent support orders may take.</param>
    /// <param name="disposable">The disposable earnings of the pay.</param>
    /// <param name="weeks">The weeks of the pay period.</param>
    /// <param name="supportTaken">What the support orders before it took.</param>
    /// <param name="taken">What every order before it took.</param>
    /// <returns>The limit.</returns>
    public static decimal Limit(GarnishmentOrder order, decimal? supportPercent, decimal disposable, decimal weeks, decimal supportTaken, decimal taken)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (order.Type == GarnishmentType.Support)
        {
            return (disposable * (supportPercent ?? 0) / 100m) - supportTaken;
        }

        if (order.Type == GarnishmentType.Bankruptcy)
        {
            return disposable - taken;
        }

        // A levy takes what is left above its exempt amount, for a federal one always and for a state one that has one.
        if (order.Type == GarnishmentType.FederalTaxLevy || (order.Type == GarnishmentType.StateTaxLevy && order.ExemptAmount is not null))
        {
            return disposable - taken - (order.ExemptAmount ?? 0);
        }

        var limit = order.LimitPercent is { } percent ? disposable * percent / 100m : disposable;

        if (order.ProtectedWeeklyAmount is { } protectedWeekly)
        {
            limit = Math.Min(limit, disposable - (protectedWeekly * weeks));
        }

        return limit - taken;
    }
}
