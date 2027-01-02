using System.Globalization;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Calculation;

/// <summary>
/// Records the taxes of an earlier pay (<see cref="PayTaxAdjustment"/>). What the person owes is taken from the net pay
/// that is left, never below the minimum; the rest stays to be taken from a later pay. What the employer pays for the
/// person is on the statement as their tax and as paid by the employer, so net pay doesn't change.
/// </summary>
public sealed class TaxAdjustmentsPayCalculationStep : IPayCalculationStep
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxAdjustmentsPayCalculationStep"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxAdjustmentsPayCalculationStep(IStringLocalizer<TaxAdjustmentsPayCalculationStep> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public int Order => PayCalculationOrder.TaxAdjustments;

    /// <inheritdoc />
    public Task ExecuteAsync(PayCalculationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var (input, adjustment) in context.Inputs
            .Where(input => input.TaxAdjustment is not null)
            .Select(input => (input, input.TaxAdjustment))
            .OrderBy(pair => pair.TaxAdjustment.PayDate)
            .ThenBy(pair => pair.TaxAdjustment.TaxCode, StringComparer.Ordinal))
        {
            if (Refusal(context, adjustment) is { } refusal)
            {
                context.Blockers.Add(new PayBlocker("TaxAdjustment", refusal, adjustment.TaxCode, adjustment.Jurisdiction));

                continue;
            }

            if (adjustment.Payer == PayLinePayer.Employer)
            {
                context.Lines.Add(Line(context, input, adjustment, PayLinePayer.Employer, adjustment.EmployerAmount, adjustment.TaxableWages));

                continue;
            }

            var left = Math.Max(0, context.Net - Math.Max(0, context.MinimumNet));
            var taken = context.Round(Math.Min(adjustment.EmployeeAmount, left));
            var recorded = context.Round(taken + adjustment.EmployerAmount);

            if (taken < adjustment.EmployeeAmount)
            {
                context.Warnings.Add(S["{0} of the pay of {1}: {2} was taken and {3} is left, because net pay was too small. Take the rest from a later pay under 'Liabilities and filings' > 'Missing taxes'.", adjustment.Name ?? adjustment.TaxCode, adjustment.PayDate.ToString("d", CultureInfo.CurrentCulture), taken, adjustment.EmployeeAmount - taken]);
            }

            // Nothing could be taken: the wages come with the first part that is.
            if (recorded == 0 && adjustment.EmployeeAmount != 0)
            {
                continue;
            }

            context.Lines.Add(Line(context, input, adjustment, PayLinePayer.Employee, recorded, adjustment.TaxableWages));

            if (adjustment.EmployerAmount != 0)
            {
                context.Lines.Add(new PayStatementLine
                {
                    Type = PayLineType.Reimbursement,
                    Description = S["{0} paid by the employer", adjustment.Name ?? adjustment.TaxCode],
                    Amount = context.Round(adjustment.EmployerAmount),
                    Payer = PayLinePayer.Employer,
                    CorrectsStatementId = adjustment.StatementId,
                    CorrectsPayDate = adjustment.PayDate,
                });
            }
        }

        return Task.CompletedTask;
    }

    // Why the tax can't be recorded in this pay, or null.
    private string Refusal(PayCalculationContext context, PayTaxAdjustment adjustment)
    {
        if (context.Employer?.ClosedYears.Contains(adjustment.PayDate.Year) == true)
        {
            return S["The employer's year {0} is closed, so {1} of the pay of {2} can't be recorded: reopen it at year end first.", adjustment.PayDate.Year, adjustment.TaxCode, adjustment.PayDate.ToString("d", CultureInfo.CurrentCulture)];
        }

        return adjustment.Payer == PayLinePayer.Employee && !PayTaxRecovery.CanRecord(adjustment.TaxCode, adjustment.TaxCategory, adjustment.PayDate, context.PayDate)
            ? S["{0} of the pay of {1} can only be corrected in the same calendar year.", adjustment.TaxCode, adjustment.PayDate.ToString("d", CultureInfo.CurrentCulture)]
            : null;
    }

    private PayStatementLine Line(PayCalculationContext context, PayInput input, PayTaxAdjustment adjustment, PayLinePayer payer, decimal amount, decimal wages)
        => new()
        {
            Type = PayLineType.Tax,
            TaxCode = adjustment.TaxCode,
            TaxCategory = adjustment.TaxCategory,
            Description = S["{0} of the pay of {1}", adjustment.Name ?? adjustment.TaxCode, adjustment.PayDate.ToString("d", CultureInfo.CurrentCulture)],
            Jurisdiction = adjustment.Jurisdiction,
            RemittedTo = string.IsNullOrEmpty(adjustment.RemittedTo) ? null : adjustment.RemittedTo,
            Payer = payer,
            Amount = context.Round(amount),
            TaxableWages = context.Round(wages),
            SubjectWages = adjustment.SubjectWages is { } subject ? context.Round(subject) : null,
            CorrectsStatementId = adjustment.StatementId,
            CorrectsPayDate = adjustment.PayDate,
            Sources = [new PayInputReference(input.SourceKind, input.SourceId)],
        };
}
