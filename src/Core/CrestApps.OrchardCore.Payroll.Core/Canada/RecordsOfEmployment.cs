using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Works out a record of employment from the final pay statements: the insurable hours and earnings of each pay period,
/// the last one first, a period with no pay included, and the vacation pay paid out at the end.
/// </summary>
public sealed class RecordsOfEmployment
{
    private static readonly string[] _insurance = [CanadaIncomeTax.TaxCodes.EmploymentInsurance, CanadaIncomeTax.TaxCodes.EmploymentInsuranceQuebec];

    // The kinds of pay codes whose hours are hours of work or paid leave. A premium on top, such as a shift differential,
    // repeats the hours of the work it is paid for.
    private static readonly HashSet<string> _hours = new(
        [PayCodeKinds.Regular, PayCodeKinds.Overtime, PayCodeKinds.DoubleTime, PayCodeKinds.Holiday, PayCodeKinds.PaidTimeOff, PayCodeKinds.CallBack, PayCodeKinds.Salary],
        StringComparer.OrdinalIgnoreCase);

    // The kinds only someone at work is paid, when the line has hours.
    private static readonly HashSet<string> _work = new([PayCodeKinds.Regular, PayCodeKinds.Overtime, PayCodeKinds.DoubleTime, PayCodeKinds.Weekend, PayCodeKinds.CallBack, PayCodeKinds.Commission], StringComparer.OrdinalIgnoreCase);

    // The kinds that need no hours to say so.
    private static readonly HashSet<string> _workWithoutHours = new([PayCodeKinds.Salary, PayCodeKinds.Tips], StringComparer.OrdinalIgnoreCase);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordsOfEmployment"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordsOfEmployment(IStringLocalizer<RecordsOfEmployment> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Fills a draft's final period end, pay periods, vacation pay paid out and notes from a person's statements, for its
    /// first day worked, last day paid and pay frequency.
    /// </summary>
    /// <param name="record">The draft.</param>
    /// <param name="statements">The person's final statements, reversals included.</param>
    /// <param name="codes">The pay codes, by id.</param>
    public void Fill(RecordOfEmployment record, IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        var paid = statements
            .Where(statement => statement.PeriodEnd >= record.FirstDayWorked)
            .GroupBy(statement => (statement.PeriodStart, statement.PeriodEnd))
            .ToDictionary(group => group.Key, group => group.ToList());

        record.Notes = [];
        record.Periods = [];
        record.VacationPay = 0;

        var last = paid.Keys.Where(period => period.PeriodStart <= record.LastDayPaid && period.PeriodEnd >= record.LastDayPaid).OrderByDescending(period => period.PeriodEnd).ToList();

        if (last.Count == 0)
        {
            record.Notes.Add(S["No final pay statement covers the last day paid, {0}: process that pay first, or correct the day.", record.LastDayPaid.ToString("d", System.Globalization.CultureInfo.CurrentCulture)]);
            record.FinalPeriodEnd = record.LastDayPaid;

            return;
        }

        var (start, end) = last[0];

        record.FinalPeriodEnd = end;

        // The record holds no more pay periods than its type counts.
        while (end >= record.FirstDayWorked && start <= end && record.Periods.Count < RecordOfEmployment.MostPeriods(record.Frequency))
        {
            record.Periods.Add(new RecordOfEmploymentPeriod { Start = start, End = end });

            (start, end) = Before(start, record.Frequency, paid.Keys);
        }

        // The work is insurable in a year with a premium: once the year's most is paid, later statements have none.
        var insured = paid.Values.SelectMany(group => group)
            .GroupBy(statement => statement.PayDate.Year)
            .Where(group => PayrollFilingSums.HasTax(group, _insurance))
            .Select(group => group.Key)
            .ToHashSet();
        var warnedHours = false;

        var oldest = record.Periods[^1].Start;
        var isFull = oldest > record.FirstDayWorked;

        // The person came back after the last day paid: that pay is for another record. Vacation or a holiday paid later is not.
        var backOn = paid
            .Where(pay => pay.Key.PeriodStart > record.FinalPeriodEnd && IsWork(pay.Value, codes))
            .Select(pay => (DateOnly?)pay.Key.PeriodStart)
            .Min();

        if (backOn is { } back)
        {
            record.Notes.Add(S["The person worked again from {0}: pay from that day on isn't in this record.", back.ToString("d", System.Globalization.CultureInfo.CurrentCulture)]);
        }

        // A commission may be paid long after the sale, so on its own it doesn't tell whether the person came back.
        var commissionOn = paid
            .Where(pay => pay.Key.PeriodStart > record.FinalPeriodEnd && !(pay.Key.PeriodStart >= backOn) && Earnings(pay.Value, codes).Where(pair => string.Equals(pair.Code.Kind, PayCodeKinds.Commission, StringComparison.OrdinalIgnoreCase)).Sum(pair => pair.Line.Amount) > 0)
            .Select(pay => (DateOnly?)pay.Key.PeriodStart)
            .Min();

        if (commissionOn is { } commission)
        {
            record.Notes.Add(S["Commission paid for {0} or later is in the final pay period. If the person had come back to work by then, take it out: it is for another record.", commission.ToString("d", System.Globalization.CultureInfo.CurrentCulture)]);
        }

        foreach (var ((from, to), group) in paid)
        {
            if (from >= backOn || (isFull && to < oldest))
            {
                continue;
            }

            // Pay for days after the last day paid, such as vacation paid out later, belongs to the final period.
            var period = record.Periods.FirstOrDefault(candidate => candidate.Start <= to && candidate.End >= to) ?? (from > record.FinalPeriodEnd ? record.Periods[0] : record.Periods.FirstOrDefault(candidate => candidate.End >= from) ?? record.Periods[^1]);

            if (!group.Any(statement => insured.Contains(statement.PayDate.Year)))
            {
                continue;
            }

            var earnings = PayrollFilingSums.Wages(group, codes, CanadaIncomeTax.Categories.InsurableEarnings);
            var hours = Hours(group, codes);

            period.Earnings += earnings;
            period.Hours += hours;

            if (ReferenceEquals(period, record.Periods[0]))
            {
                record.VacationPay += VacationPaidOut(group, codes);
            }

            if (earnings > 0 && hours == 0 && !warnedHours && !OnlyPaidOut(group, codes))
            {
                warnedHours = true;
                record.Notes.Add(S["Some pay periods have insurable earnings and no hours, such as a salary. Enter the hours the person was paid for."]);
            }
        }

        if (record.Periods.All(period => period.Earnings == 0))
        {
            record.Notes.Add(S["No statement has an Employment Insurance premium, so there are no insurable earnings. Enter them if the work was insurable."]);
        }
    }

    /// <summary>
    /// Lists what is missing or doesn't fit before a record can be issued.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The messages; none when it is complete.</returns>
    public IReadOnlyList<string> Problems(RecordOfEmployment record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var problems = new List<string>();

        if (record.FirstDayWorked == default || record.LastDayPaid == default || record.LastDayPaid < record.FirstDayWorked)
        {
            problems.Add(S["Enter the first day worked and the last day paid, which comes on or after it."]);
        }

        if (record.FinalPeriodEnd < record.LastDayPaid)
        {
            problems.Add(S["The final pay period ends on or after the last day paid."]);
        }

        if (string.IsNullOrWhiteSpace(record.ReasonCode))
        {
            problems.Add(S["Enter the code of the reason for issuing the record, from Service Canada's guide."]);
        }

        if (record.Recall == RecordOfEmploymentRecall.Date && (record.RecallDate is not { } back || back <= record.LastDayPaid))
        {
            problems.Add(S["Enter the day the person is expected back, after the last day paid."]);
        }

        if (record.Periods.Count == 0)
        {
            problems.Add(S["The record has no pay period."]);
        }

        if (record.Periods.Any(period => period.Hours < 0 || period.Earnings < 0) || record.VacationPay < 0 || record.OtherMoney < 0)
        {
            problems.Add(S["Hours and amounts can't be below zero."]);
        }

        return problems;
    }

    /// <summary>
    /// Gets the pay period before one: a paid one that ends the day before or later, else one of the frequency's length.
    /// </summary>
    private static (DateOnly Start, DateOnly End) Before(DateOnly start, PayFrequency frequency, IEnumerable<(DateOnly Start, DateOnly End)> paid)
    {
        if (start <= DateOnly.MinValue.AddDays(400))
        {
            return (start, start.AddDays(-1));
        }

        var end = start.AddDays(-1);
        var first = frequency switch
        {
            PayFrequency.Weekly => end.AddDays(-6),
            PayFrequency.Biweekly => end.AddDays(-13),
            PayFrequency.FourWeekly => end.AddDays(-27),
            PayFrequency.SemiMonthly => end.Day > 15 ? new DateOnly(end.Year, end.Month, 16) : new DateOnly(end.Year, end.Month, 1),
            PayFrequency.Monthly => start.AddMonths(-1),
            PayFrequency.Quarterly => start.AddMonths(-3),
            _ => end.AddDays(-13),
        };
        var known = paid.Where(period => period.End == end).OrderByDescending(period => period.Start).FirstOrDefault();

        return known == default ? (first, end) : known;
    }

    // Reversals of a voided statement take its hours and its salary back.
    private static bool IsWork(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes)
    {
        var lines = Earnings(statements, codes).Where(pair => string.IsNullOrEmpty(pair.Line.RetroFor)).ToList();

        return lines.Where(pair => _work.Contains(pair.Code.Kind ?? string.Empty) && pair.Line.Amount != 0).Sum(pair => pair.Line.Hours ?? 0) > 0
            || lines.Where(pair => _workWithoutHours.Contains(pair.Code.Kind ?? string.Empty)).Sum(pair => pair.Line.Amount) > 0;
    }

    // Hours of time off paid out instead of taken aren't insurable.
    private static decimal Hours(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes)
        => Earnings(statements, codes).Where(pair => _hours.Contains(pair.Code.Kind ?? string.Empty) && pair.Line.Amount != 0 && string.IsNullOrEmpty(pair.Line.RetroFor) && !IsPaidOut(pair.Line, pair.Code) && IsInsurable(pair.Code)).Sum(pair => pair.Line.Hours ?? 0);

    // Vacation pay is paid out when its input says so or it has no hours: a leave taken has the hours it was for.
    private static decimal VacationPaidOut(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes)
        => Earnings(statements, codes).Where(pair => IsPaidOut(pair.Line, pair.Code)).Sum(pair => pair.Line.Amount);

    private static bool OnlyPaidOut(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes)
        => Earnings(statements, codes).Where(pair => pair.Line.Amount != 0).All(pair => IsPaidOut(pair.Line, pair.Code) || !_hours.Contains(pair.Code.Kind ?? string.Empty));

    private static bool IsPaidOut(PayStatementLine line, PayCode code)
        => string.Equals(code.Kind, PayCodeKinds.PaidTimeOff, StringComparison.OrdinalIgnoreCase)
            && (line.Hours is null or 0 || (line.Sources ?? []).Any(source => source.SourceKind == PayrollConstants.TimeOffPayoutSourceKind));

    private static bool IsInsurable(PayCode code)
        => PayCodeTaxMatrix.WagesFor(CanadaIncomeTax.Categories.InsurableEarnings, [new PayCodeAmount(code, 1m)]) != 0;

    private static IEnumerable<(PayStatementLine Line, PayCode Code)> Earnings(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes)
        => statements.SelectMany(statement => statement.Lines)
            .Where(line => line.Type == PayLineType.Earning && line.PayCodeId is not null && codes.ContainsKey(line.PayCodeId))
            .Select(line => (line, codes[line.PayCodeId]));
}
