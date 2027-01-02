using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stores pay statements in the Payroll collection. A statement that is not a draft is never deleted: a correction is a
/// reversing statement.
/// </summary>
public sealed class PayStatementStore : DocumentCatalog<PayStatement, PayrollPayStatementIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayStatementStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public PayStatementStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    // Processing, voiding and a review must not write over each other's statement.
    protected override bool CheckConcurrency => true;

    /// <summary>
    /// Lists the statements matching a filter on the index.
    /// </summary>
    /// <param name="filter">The filter.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The statements.</returns>
    public async Task<IReadOnlyList<PayStatement>> ListAsync(System.Linq.Expressions.Expression<Func<PayrollPayStatementIndex, bool>> filter, CancellationToken cancellationToken = default)
        => (await Session.Query<PayStatement, PayrollPayStatementIndex>(filter, collection: CollectionName).ListAsync(cancellationToken)).ToList();

    /// <summary>
    /// Lists the final statements of an employer by the day their taxes belong to, from one day to another: a line that
    /// corrects an earlier pay is with that pay's lines, so deposits, returns and wage files count it in the period of that
    /// pay and add up its wages and people once. When that pay isn't listed or was voided, the line is on a copy of its
    /// own statement with the corrected pay's date. Never save what it returns.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The statements by pay date.</returns>
    public async Task<IReadOnlyList<PayStatement>> ListByTaxDayAsync(string employerId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var fromDay = PayrollPayStatementLineIndex.DayNumber(from);
        var toDay = PayrollPayStatementLineIndex.DayNumber(to);
        var paid = await ListAsync(index => index.EmployerId == employerId && index.PayDay >= fromDay && index.PayDay <= toDay, cancellationToken);
        var corrected = await Session.Query<PayStatement, PayrollPayStatementLineIndex>(index => index.EmployerId == employerId && index.PayDay >= fromDay && index.PayDay <= toDay, collection: CollectionName).ListAsync(cancellationToken);
        var result = new List<PayStatement>();

        foreach (var statement in paid.Concat(corrected).DistinctBy(statement => statement.ItemId).Where(statement => statement.Status is not PayStatementStatus.Draft))
        {
            if (!statement.Lines.Any(line => line.CorrectsPayDate is not null))
            {
                result.Add(statement);

                continue;
            }

            if (statement.PayDate >= from && statement.PayDate <= to)
            {
                result.Add(Part(statement, statement.PayDate, statement.Gross, statement.Lines.Where(line => line.CorrectsPayDate is null)));
            }

            foreach (var lines in statement.Lines.Where(line => line.CorrectsPayDate >= from && line.CorrectsPayDate <= to).GroupBy(line => line.CorrectsPayDate.Value))
            {
                result.Add(Part(statement, lines.Key, 0, lines));
            }
        }

        // The pay a correction is of and the correction are one pay for a return, unless one of them was voided.
        var pays = result
            .Where(statement => !IsVoided(statement) && !statement.Lines.Any(line => line.CorrectsPayDate is not null))
            .ToDictionary(statement => statement.ItemId, StringComparer.Ordinal);

        foreach (var correction in result.Where(statement => !IsVoided(statement) && statement.Lines.Any(line => line.CorrectsPayDate is not null)).ToList())
        {
            var left = new List<PayStatementLine>();

            foreach (var line in correction.Lines)
            {
                if (line.CorrectsStatementId is null || !pays.TryGetValue(line.CorrectsStatementId, out var pay) || pay.PayDate != correction.PayDate)
                {
                    left.Add(line);

                    continue;
                }

                var index = result.IndexOf(pay);

                pays[pay.ItemId] = result[index] = Part(pay, pay.PayDate, pay.Gross, [.. pay.Lines, line]);
            }

            result.Remove(correction);

            if (left.Count > 0)
            {
                result.Add(Part(correction, correction.PayDate, correction.Gross, left));
            }
        }

        return [.. result.OrderBy(statement => statement.PayDate)];
    }

    /// <summary>
    /// Lists what the tax lines of an employer's final statements come to on each day of a span, a line that corrects an
    /// earlier pay on that pay's day. Read from the index, so no statement is loaded.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="withCorrections">Whether to count the lines that correct an earlier pay, or only the taxes as the pay was first taxed.</param>
    /// <param name="apart">The staff members whose taxes are added up apart from everyone else's, such as farm workers.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The day, the tax's key (<see cref="PayAccumulators.TaxKey"/>), its jurisdiction, whether it is of the people added up apart, and the amount in minor units.</returns>
    public async Task<IReadOnlyList<(DateOnly Day, string Key, string Jurisdiction, bool Apart, long AmountMinor)>> ListTaxAmountsAsync(string employerId, DateOnly from, DateOnly to, bool withCorrections, IReadOnlySet<string> apart, CancellationToken cancellationToken = default)
    {
        var fromDay = PayrollPayStatementLineIndex.DayNumber(from);
        var toDay = PayrollPayStatementLineIndex.DayNumber(to);
        var paid = (await Session.QueryIndex<PayrollPayStatementIndex>(index => index.EmployerId == employerId && index.PayDay >= fromDay && index.PayDay <= toDay, collection: CollectionName).ListAsync(cancellationToken))
            .ToDictionary(index => index.ItemId, index => index.PayDay, StringComparer.Ordinal);
        var lines = await Session.QueryIndex<PayrollPayStatementLineIndex>(index => index.EmployerId == employerId && index.PayDay >= fromDay && index.PayDay <= toDay && index.LineType == nameof(PayLineType.Tax), collection: CollectionName).ListAsync(cancellationToken);

        return [.. lines
            .Where(line => withCorrections || (paid.TryGetValue(line.StatementId, out var payDay) && payDay == line.PayDay))
            .GroupBy(line => (line.PayDay, line.LineKey, line.Jurisdiction, Apart: apart?.Contains(line.StaffMemberId ?? string.Empty) == true))
            .Select(group => (new DateOnly(group.Key.PayDay / 10000, group.Key.PayDay / 100 % 100, group.Key.PayDay % 100), group.Key.LineKey, group.Key.Jurisdiction, group.Key.Apart, group.Sum(line => line.AmountMinor)))];
    }

    /// <summary>
    /// Lists the staff members an employer paid from one day to another.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The staff members.</returns>
    public async Task<IReadOnlySet<string>> ListPaidStaffAsync(string employerId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var fromDay = PayrollPayStatementLineIndex.DayNumber(from);
        var toDay = PayrollPayStatementLineIndex.DayNumber(to);

        return (await Session.QueryIndex<PayrollPayStatementIndex>(index => index.EmployerId == employerId && index.PayDay >= fromDay && index.PayDay <= toDay && index.Status != nameof(PayStatementStatus.Draft), collection: CollectionName).ListAsync(cancellationToken))
            .Select(index => index.StaffMemberId ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Finds the first pay date of an employer's final statements from one day to another.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The pay date, or <see langword="null"/> when nothing was paid.</returns>
    public async Task<DateOnly?> FirstPayDateAsync(string employerId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var fromDay = PayrollPayStatementLineIndex.DayNumber(from);
        var toDay = PayrollPayStatementLineIndex.DayNumber(to);
        var first = await Session.QueryIndex<PayrollPayStatementIndex>(index => index.EmployerId == employerId && index.PayDay >= fromDay && index.PayDay <= toDay && index.Status != nameof(PayStatementStatus.Draft), collection: CollectionName)
            .OrderBy(index => index.PayDay)
            .FirstOrDefaultAsync(cancellationToken);

        return DayOf(first);
    }

    /// <summary>
    /// Finds the last pay date of an employer's final statements: a day to come when a run was processed ahead of it.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The pay date, or <see langword="null"/> when nothing was paid.</returns>
    public async Task<DateOnly?> LastPayDateAsync(string employerId, CancellationToken cancellationToken = default)
        => DayOf(await Session.QueryIndex<PayrollPayStatementIndex>(index => index.EmployerId == employerId && index.Status != nameof(PayStatementStatus.Draft), collection: CollectionName)
            .OrderByDescending(index => index.PayDay)
            .FirstOrDefaultAsync(cancellationToken));

    private static DateOnly? DayOf(PayrollPayStatementIndex index)
        => index is null ? null : new DateOnly(index.PayDay / 10000, index.PayDay / 100 % 100, index.PayDay % 100);

    private static bool IsVoided(PayStatement statement)
        => !string.IsNullOrEmpty(statement.VoidOf) || !string.IsNullOrEmpty(statement.VoidedBy);

    private static PayStatement Part(PayStatement statement, DateOnly payDate, decimal gross, IEnumerable<PayStatementLine> lines)
        => new()
        {
            ItemId = statement.ItemId,
            Number = statement.Number,
            RunId = statement.RunId,
            ProfileId = statement.ProfileId,
            StaffMemberId = statement.StaffMemberId,
            EmployerId = statement.EmployerId,
            PayDate = payDate,
            PeriodStart = statement.PeriodStart,
            PeriodEnd = statement.PeriodEnd,
            Currency = statement.Currency,
            Gross = gross,
            Net = statement.Net,
            Lines = [.. lines],

            // A part that is a correction alone has no gross of its own, and no hours.
            SalariedHours = gross == 0 ? null : statement.SalariedHours,
            SalariedHoursWorked = gross == 0 ? null : statement.SalariedHoursWorked,
            SalariedHoursAtSites = gross == 0 ? [] : statement.SalariedHoursAtSites,
            VoidOf = statement.VoidOf,
            VoidedBy = statement.VoidedBy,
            Snapshot = statement.Snapshot,
            Status = statement.Status,
            CreatedUtc = statement.CreatedUtc,
            ProcessedUtc = statement.ProcessedUtc,
            ModifiedUtc = statement.ModifiedUtc,
        };

    /// <inheritdoc />
    protected override ValueTask DeletingAsync(PayStatement entry)
    {
        if (entry.Status != PayStatementStatus.Draft)
        {
            throw new InvalidOperationException("A pay statement that is final can't be deleted: void it instead.");
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Reads the accumulators from the line rows of statements that are not drafts.
/// </summary>
public sealed class PayAccumulatorService : IPayAccumulatorService
{
    private readonly ISession _session;
    private readonly IEmployerManager _employers;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayAccumulatorService"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="employers">The employers, for the currency of the amounts.</param>
    public PayAccumulatorService(ISession session, IEmployerManager employers)
    {
        _session = session;
        _employers = employers;
    }

    /// <inheritdoc />
    public async Task<PayAccumulators> GetAsync(string staffMemberId, string employerId, DateOnly payDate, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken = default)
    {
        var payDay = PayrollPayStatementLineIndex.DayNumber(payDate);
        var periodStartDay = PayrollPayStatementLineIndex.DayNumber(periodStart);
        var periodEndDay = PayrollPayStatementLineIndex.DayNumber(periodEnd);
        var rows = await _session.QueryIndex<PayrollPayStatementLineIndex>(row => row.StaffMemberId == staffMemberId && row.EmployerId == employerId && row.PayDay <= payDay, collection: PayrollConstants.CollectionName)
            .ListAsync(cancellationToken);
        var currency = (await _employers.FindByIdAsync(employerId, cancellationToken))?.Currency;

        return Sum(rows, payDate, periodStartDay, periodEndDay, currency);
    }

    /// <summary>
    /// Sums line rows into accumulators.
    /// </summary>
    /// <param name="rows">The rows, of one person and employer, paid on or before the pay date.</param>
    /// <param name="payDate">The pay date.</param>
    /// <param name="periodStartDay">The first day of the period being calculated, as a number.</param>
    /// <param name="periodEndDay">The last day of the period being calculated, as a number.</param>
    /// <param name="currency">The currency of the amounts.</param>
    /// <returns>The accumulators.</returns>
    public static PayAccumulators Sum(IEnumerable<PayrollPayStatementLineIndex> rows, DateOnly payDate, int periodStartDay, int periodEndDay, string currency)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var accumulators = new PayAccumulators();
        var unit = 1m;

        for (var i = string.IsNullOrEmpty(currency) ? 2 : CurrencyScale.GetDecimalPlaces(currency); i > 0; i--)
        {
            unit /= 10;
        }

        foreach (var row in rows)
        {
            if (string.IsNullOrEmpty(row.LineKey))
            {
                continue;
            }

            if (!accumulators.Totals.TryGetValue(row.LineKey, out var totals))
            {
                totals = new PayAccumulator();
                accumulators.Totals[row.LineKey] = totals;
            }

            var amount = row.AmountMinor * unit;
            var year = row.PayDay / 10000;
            var month = row.PayDay / 100 % 100;

            totals.Lifetime += amount;

            if (year != payDate.Year)
            {
                continue;
            }

            totals.Year += amount;
            totals.YearHours += row.HoursHundredths / 100m;
            totals.YearTaxableWages += row.TaxableWagesMinor * unit;

            if ((month - 1) / 3 == (payDate.Month - 1) / 3)
            {
                totals.Quarter += amount;
            }

            if (month == payDate.Month)
            {
                totals.Month += amount;
                totals.MonthTaxableWages += row.TaxableWagesMinor * unit;
            }

            if (row.PeriodStartDay == periodStartDay && row.PeriodEndDay == periodEndDay)
            {
                totals.Period += amount;
                totals.PeriodTaxableWages += row.TaxableWagesMinor * unit;
                totals.PeriodFlatWages += row.FlatWagesMinor * unit;
            }
        }

        return accumulators;
    }
}
