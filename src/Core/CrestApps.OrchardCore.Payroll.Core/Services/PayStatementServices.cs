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
    /// corrects an earlier pay is on a copy of its statement with only such lines and the corrected pay's date, so
    /// deposits and returns count it in the period of that pay. Never save what it returns.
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
    /// <param name="apart">The statements to tell apart, such as those of farm workers, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The day, the tax's key (<see cref="PayAccumulators.TaxKey"/>), its jurisdiction, whether it is of a statement to tell apart and the amount in minor units.</returns>
    public async Task<IReadOnlyList<(DateOnly Day, string Key, string Jurisdiction, bool Apart, long AmountMinor)>> ListTaxAmountsAsync(string employerId, DateOnly from, DateOnly to, bool withCorrections, ISet<string> apart = null, CancellationToken cancellationToken = default)
    {
        var fromDay = PayrollPayStatementLineIndex.DayNumber(from);
        var toDay = PayrollPayStatementLineIndex.DayNumber(to);
        var paid = (await Session.QueryIndex<PayrollPayStatementIndex>(index => index.EmployerId == employerId && index.PayDay >= fromDay && index.PayDay <= toDay, collection: CollectionName).ListAsync(cancellationToken))
            .ToDictionary(index => index.ItemId, index => index.PayDay, StringComparer.Ordinal);
        var lines = await Session.QueryIndex<PayrollPayStatementLineIndex>(index => index.EmployerId == employerId && index.PayDay >= fromDay && index.PayDay <= toDay && index.LineType == nameof(PayLineType.Tax), collection: CollectionName).ListAsync(cancellationToken);

        return [.. lines
            .Where(line => withCorrections || (paid.TryGetValue(line.StatementId, out var payDay) && payDay == line.PayDay))
            .GroupBy(line => (line.PayDay, line.LineKey, line.Jurisdiction, Apart: apart?.Contains(line.StatementId) == true))
            .Select(group => (new DateOnly(group.Key.PayDay / 10000, group.Key.PayDay / 100 % 100, group.Key.PayDay % 100), group.Key.LineKey, group.Key.Jurisdiction, group.Key.Apart, group.Sum(line => line.AmountMinor)))];
    }

    /// <summary>
    /// Lists the ids of an employer's statements of some pay profiles, by the people they are of.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ids.</returns>
    public async Task<ISet<string>> ListIdsOfAsync(string employerId, IReadOnlyCollection<EmployeePayProfile> profiles, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profiles);

        var ids = profiles.Select(profile => profile.ItemId).ToHashSet(StringComparer.Ordinal);
        var result = new HashSet<string>(StringComparer.Ordinal);

        foreach (var staffMemberId in profiles.Select(profile => profile.StaffMemberId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            // One person can have farm work and other work at an employer, each with its own profile.
            result.UnionWith((await ListAsync(index => index.EmployerId == employerId && index.StaffMemberId == staffMemberId, cancellationToken))
                .Where(statement => ids.Contains(statement.ProfileId ?? string.Empty))
                .Select(statement => statement.ItemId));
        }

        return result;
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

        return first is null ? null : new DateOnly(first.PayDay / 10000, first.PayDay / 100 % 100, first.PayDay % 100);
    }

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
