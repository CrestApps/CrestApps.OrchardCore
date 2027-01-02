using System.Globalization;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Schedule A of Form 940: the states wages were paid in, with the wages, rate and credit reduction of those with one, on
/// the filing's page; and that reduction among the unemployment taxes owed for the year's last quarter.
/// </summary>
public sealed class FutaCreditReductionSchedule : IPayrollFilingContributor, ITaxLiabilityContributor
{
    /// <summary>The schedule's stored name.</summary>
    public const string ScheduleName = "940-A";

    private readonly ITaxFormManager _forms;
    private readonly IIncomeTaxRuleManager _rules;
    private readonly PayrollFilingContextLoader _contexts;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FutaCreditReductionSchedule"/> class.
    /// </summary>
    /// <param name="forms">The tax forms.</param>
    /// <param name="rules">The income tax rules.</param>
    /// <param name="contexts">Loads what a year is worked out from.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FutaCreditReductionSchedule(ITaxFormManager forms, IIncomeTaxRuleManager rules, PayrollFilingContextLoader contexts, IStringLocalizer<FutaCreditReductionSchedule> stringLocalizer)
    {
        _forms = forms;
        _rules = rules;
        _contexts = contexts;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task ContributeAsync(PayrollFilingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!string.Equals(context.Filing.Form, UnitedStatesTaxForms.Form940, StringComparison.OrdinalIgnoreCase)
            || await _forms.FindByNameAsync(context.Filing.Form, cancellationToken) is not { } form)
        {
            return;
        }

        var reductions = await ReductionsAsync(form, context, cancellationToken);
        var hasReduction = reductions.Any(reduction => reduction.Rate > 0);

        // One state without a reduction needs no Schedule A.
        if (!hasReduction && reductions.Count < 2)
        {
            return;
        }

        context.Filing.Schedules.Add(new PayrollFilingSchedule
        {
            Name = ScheduleName,
            Title = S["Schedule A: multi-state employer and credit reduction information"],
            Note = S["Mark every state listed. Wages are entered only for a state with a reduction rate."],
            RowTitle = S["State"],
            Columns = [S["FUTA taxable wages"], S["Reduction rate"], S["Credit reduction"]],
            Rows = [.. reductions.Select(reduction => new PayrollFilingScheduleRow
            {
                Label = reduction.State,
                Amounts = reduction.Rate > 0
                    ? [Money(reduction.Wages), reduction.Rate.ToString("0.000", CultureInfo.InvariantCulture), Money(reduction.Amount)]
                    : [string.Empty, string.Empty, string.Empty],
            })],
            Totals = [string.Empty, string.Empty, Money(reductions.Sum(reduction => reduction.Amount))],
        });
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AddedTaxLiability>> ListAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(employer);

        var owed = new List<AddedTaxLiability>();

        // The reduction is a liability of the fourth quarter of its year.
        for (var year = from.Year; year <= to.Year; year++)
        {
            var day = new DateOnly(year, 12, 31);

            if (to < new DateOnly(year, 10, 1) || from > day
                || await _forms.FindByNameAsync(UnitedStatesTaxForms.Form940, cancellationToken) is not { Enabled: true } form
                || !FutaWages.RatesFor(form, year).Values.Any(rate => rate > 0))
            {
                continue;
            }

            var context = await _contexts.LoadAsync(employer, new PayrollFiling { EmployerId = employer.ItemId, Form = form.Name, Year = year }, new DateOnly(year, 1, 1), day, cancellationToken);
            var amount = (await ReductionsAsync(form, context, cancellationToken)).Sum(reduction => reduction.Amount);

            if (amount > 0)
            {
                owed.Add(new AddedTaxLiability(form.Jurisdiction, TaxLiabilityGroups.Unemployment, day, amount));
            }
        }

        return owed;
    }

    private async Task<IReadOnlyList<FutaCreditReduction>> ReductionsAsync(TaxForm form, PayrollFilingContext context, CancellationToken cancellationToken)
    {
        var rules = (await _rules.ListAsync(cancellationToken)).Where(rule => rule.AppliesOn(context.To)).ToList();

        return FutaWages.Of(PayrollTaxFormFiling.Reported(form, context), context.Codes, context.WorkJurisdictions, FutaWages.WageBase(form, context.Filing.Year, rules))
            .Reductions(FutaWages.RatesFor(form, context.Filing.Year));
    }

    private static string Money(decimal amount)
        => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
