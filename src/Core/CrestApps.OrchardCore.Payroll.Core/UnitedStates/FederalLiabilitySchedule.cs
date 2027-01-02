using System.Globalization;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// When the taxes of Forms 941, 943, 944 and 945 were owed: the monthly amounts of the form itself for a monthly
/// depositor, or the daily amounts of its record of liability (Schedule B, Form 943-A or Form 945-A) for a semiweekly one.
/// </summary>
public sealed class FederalLiabilitySchedule : IPayrollFilingContributor
{
    /// <summary>The stored name of the table of a monthly depositor.</summary>
    public const string MonthlyName = "Monthly";

    private readonly ITaxFormManager _forms;
    private readonly ITaxAgencyManager _agencies;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FederalLiabilitySchedule"/> class.
    /// </summary>
    /// <param name="forms">The tax forms.</param>
    /// <param name="agencies">The agencies, for the limits of the Internal Revenue Service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FederalLiabilitySchedule(ITaxFormManager forms, ITaxAgencyManager agencies, IStringLocalizer<FederalLiabilitySchedule> stringLocalizer)
    {
        _forms = forms;
        _agencies = agencies;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task ContributeAsync(PayrollFilingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var filing = context.Filing;

        // The line with the total the liability has to add up to, and where it is reported.
        (string Total, string Daily, string DailyTitle, string MonthlyTitle)? found = filing.Form?.ToUpperInvariant() switch
        {
            UnitedStatesTaxForms.Form941 => ("12", "941-B", S["Schedule B: liability of each pay day"], S["Line 16: liability of each month"]),
            UnitedStatesTaxForms.Form943 => ("13", "943-A", S["Form 943-A: liability of each pay day"], S["Line 17: liability of each month"]),
            UnitedStatesTaxForms.Form944 => ("9", "945-A", S["Form 945-A: liability of each pay day"], S["Line 13: liability of each month"]),
            UnitedStatesTaxForms.Form945 => ("3", "945-A", S["Form 945-A: liability of each pay day"], S["Line 7: liability of each month"]),
            _ => null,
        };

        if (found is not { } report)
        {
            return;
        }

        var agency = await _agencies.FindAsync(UnitedStatesTaxForms.Jurisdiction, GroupOf(filing.Form), cancellationToken);

        if (agency is null)
        {
            filing.Notes.Add(S["The liability by date is missing: the deposit rules of the Internal Revenue Service aren't on record. Run the recipe 'United States payroll taxes: the agencies and their deposit rules', then prepare the form again."]);

            return;
        }

        if (filing.Boxes.GetValueOrDefault(report.Total) < agency.WithReturnBelow
            || await _forms.FindByNameAsync(filing.Form, cancellationToken) is not { } form)
        {
            return;
        }

        var total = filing.Boxes[report.Total];
        var backupWithholding = string.Equals(filing.Form, UnitedStatesTaxForms.Form945, StringComparison.OrdinalIgnoreCase);
        var owed = PayrollTaxFormFiling.Reported(form, context)
            .GroupBy(statement => statement.PayDate)
            .Select(day => (Day: day.Key, Amount: day.SelectMany(statement => statement.Lines).Where(line => IsReported(line, backupWithholding)).Sum(line => line.Amount)))
            .OrderBy(day => day.Day)
            .ToList();
        var semiweekly = TaxLiabilityService.ScheduleOf(context.Employer, new TaxAgency { Jurisdiction = form.Jurisdiction, Group = TaxLiabilityGroups.Withholding }) == DepositSchedules.SemiWeekly;

        if (!semiweekly && agency.NextDayFrom is { } nextDay && owed.GroupBy(day => day.Day.Month).Any(month => month.Sum(day => day.Amount) >= nextDay))
        {
            semiweekly = true;
            filing.Notes.Add(S["The employer owed {0} or more in a month, which makes it a semiweekly depositor from the next day through the end of the next year: the liability is listed by day. Set the deposit schedule of its US registration to semiweekly.", nextDay.ToString("N0", CultureInfo.CurrentCulture)]);
        }

        var schedule = semiweekly
            ? Daily(report.Daily, report.DailyTitle, owed)
            : Monthly(report.Total, report.MonthlyTitle, owed, context);

        filing.Schedules.Add(schedule);

        if (decimal.Parse(schedule.Totals[0], CultureInfo.InvariantCulture) != total)
        {
            filing.Notes.Add(S["The liability by date adds up to {0}, not to the {1} of line {2}. It has to be the same: check the amounts typed on the draft and the pay runs of the period.", decimal.Parse(schedule.Totals[0], CultureInfo.InvariantCulture).ToString("N2", CultureInfo.CurrentCulture), total.ToString("N2", CultureInfo.CurrentCulture), report.Total]);
        }
    }

    /// <summary>
    /// Works out the amounts to enter: a negative one is entered as zero and lowers the next.
    /// </summary>
    /// <param name="amounts">The amounts, in order.</param>
    /// <returns>The amounts to enter, in the same order.</returns>
    public static IReadOnlyList<decimal> Entered(IEnumerable<decimal> amounts)
    {
        ArgumentNullException.ThrowIfNull(amounts);

        var entered = new List<decimal>();
        var carried = 0m;

        foreach (var amount in amounts)
        {
            carried += amount;
            entered.Add(Math.Max(0, carried));
            carried = Math.Min(0, carried);
        }

        // Nothing comes after the last one to lower: what is left lowers the ones before.
        for (var index = entered.Count - 1; index >= 0 && carried < 0; index--)
        {
            var lowered = Math.Min(entered[index], -carried);

            entered[index] -= lowered;
            carried += lowered;
        }

        return entered;
    }

    /// <summary>
    /// Gets the group of taxes a federal form reports (<see cref="TaxLiabilityGroups"/>).
    /// </summary>
    /// <param name="form">The form.</param>
    /// <returns>The group.</returns>
    public static string GroupOf(string form)
        => form?.ToUpperInvariant() switch
        {
            UnitedStatesTaxForms.Form943 => TaxLiabilityGroups.FarmWithholding,
            UnitedStatesTaxForms.Form945 => TaxLiabilityGroups.NonPayrollWithholding,
            _ => TaxLiabilityGroups.Withholding,
        };

    private PayrollFilingSchedule Daily(string name, string title, List<(DateOnly Day, decimal Amount)> owed)
    {
        var entered = Entered(owed.Select(day => day.Amount));
        var rows = new List<PayrollFilingScheduleRow>();

        foreach (var month in owed.Select((day, index) => (day.Day, Amount: entered[index])).GroupBy(day => day.Day.Month))
        {
            var days = month.Where(day => day.Amount != 0).ToList();

            rows.AddRange(days.Select(day => Row(day.Day.ToString("d", CultureInfo.CurrentCulture), day.Amount, day.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))));

            if (days.Count > 0)
            {
                rows.Add(Row(S["Total of {0}", CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(month.Key)], days.Sum(day => day.Amount)));
            }
        }

        return new PayrollFilingSchedule
        {
            Name = name,
            Title = title,
            Note = S["For a semiweekly depositor: enter each amount on the line of its day, the date the wages were paid, and attach it."],
            RowTitle = S["Pay date"],
            Columns = [S["Tax liability"]],
            Rows = rows,
            Totals = [Money(entered.Sum())],
        };
    }

    private PayrollFilingSchedule Monthly(string totalLine, string title, List<(DateOnly Day, decimal Amount)> owed, PayrollFilingContext context)
    {
        var months = Enumerable.Range(context.From.Month, context.To.Month - context.From.Month + 1).ToList();
        var entered = Entered(months.Select(month => owed.Where(day => day.Day.Month == month).Sum(day => day.Amount)));

        return new PayrollFilingSchedule
        {
            Name = MonthlyName,
            Title = title,
            Note = S["For a monthly depositor. The total is the same as line {0}.", totalLine],
            RowTitle = S["Month"],
            Columns = [S["Tax liability"]],
            Rows = [.. months.Select((month, index) => Row(CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(month), entered[index], month.ToString(CultureInfo.InvariantCulture)))],
            Totals = [Money(entered.Sum())],
        };
    }

    // The federal income tax and both sides of Social Security and Medicare; on Form 945, backup withholding.
    private static bool IsReported(PayStatementLine line, bool backupWithholding)
        => line.Type == PayLineType.Tax && (backupWithholding
            ? line.TaxCode == UnitedStatesTaxForms.BackupWithholdingCode
            : line.TaxCode is UnitedStatesTaxCodes.IncomeTax or UnitedStatesTaxCodes.SocialSecurity or UnitedStatesTaxCodes.SocialSecurityEmployer
                or UnitedStatesTaxCodes.Medicare or UnitedStatesTaxCodes.MedicareEmployer or UnitedStatesTaxCodes.AdditionalMedicare);

    private static PayrollFilingScheduleRow Row(string label, decimal amount, string key = null)
        => new() { Label = label, Key = key, Amounts = [Money(amount)] };

    private static string Money(decimal amount)
        => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
