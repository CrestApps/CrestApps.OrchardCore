using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Says before a run is processed that it pays a salary another run already paid for the same days.
/// </summary>
internal static class PayRunRepeatedSalaries
{
    // Runs of overlapping periods are paid at most this many days apart.
    private const int DaysApart = 62;

    /// <summary>
    /// Lists the people of a run whose salary was already paid for days of its period.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="run">The run.</param>
    /// <param name="drafts">The run's statements.</param>
    /// <param name="only">The people calculated now, or <see langword="null"/> for everyone.</param>
    /// <param name="S">The localizer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A warning for each person.</returns>
    public static async Task<IReadOnlyList<PayRunIssue>> OfAsync(IServiceProvider services, PayRun run, IReadOnlyCollection<PayStatement> drafts, HashSet<string> only, IStringLocalizer S, CancellationToken cancellationToken)
    {
        if (!run.IsRegular)
        {
            return [];
        }

        var employerId = run.EmployerId;
        var from = PayrollPayStatementLineIndex.DayNumber(run.PayDate.AddDays(-DaysApart));
        var to = PayrollPayStatementLineIndex.DayNumber(run.PayDate.AddDays(DaysApart));
        var others = (await services.GetRequiredService<PayRunStore>().ListAsync(index => index.EmployerId == employerId && index.PayDay >= from && index.PayDay <= to, cancellationToken))
            .Where(other => other.ItemId != run.ItemId && other.IsRegular && !other.IsOpen && other.Status != PayRunStatus.Canceled && other.PeriodStart <= run.PeriodEnd && other.PeriodEnd >= run.PeriodStart)
            .ToList();

        if (others.Count == 0)
        {
            return [];
        }

        var salaries = (await services.GetRequiredService<IPayCodeManager>().GetAllAsync(cancellationToken))
            .Where(code => code.Kind == PayCodeKinds.Salary)
            .Select(code => code.ItemId)
            .ToHashSet(StringComparer.Ordinal);
        var statements = services.GetRequiredService<PayStatementStore>();
        var paid = new List<PayStatement>();

        foreach (var other in others)
        {
            var runId = other.ItemId;

            paid.AddRange(await statements.ListAsync(index => index.RunId == runId, cancellationToken));
        }

        return Of(drafts.Where(draft => only is null || only.Contains(draft.StaffMemberId)), paid, salaries, S);
    }

    /// <summary>
    /// Compares the statements of a run with those already paid for its period.
    /// </summary>
    /// <param name="drafts">The run's statements.</param>
    /// <param name="paid">The statements of the other runs.</param>
    /// <param name="salaryCodes">The ids of the pay codes of salaries.</param>
    /// <param name="S">The localizer.</param>
    /// <returns>A warning for each person paid a salary by both.</returns>
    public static IReadOnlyList<PayRunIssue> Of(IEnumerable<PayStatement> drafts, IEnumerable<PayStatement> paid, IReadOnlySet<string> salaryCodes, IStringLocalizer S)
    {
        bool PaysSalary(PayStatement statement)
            => statement.Lines.Any(line => line.Type == PayLineType.Earning && line.Amount > 0 && string.IsNullOrEmpty(line.RetroFor) && line.PayCodeId is { } code && salaryCodes.Contains(code));

        var numbers = paid
            .Where(statement => statement.Status is PayStatementStatus.Final or PayStatementStatus.Paid && PaysSalary(statement))
            .GroupBy(statement => statement.ProfileId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key ?? string.Empty, group => group.First().Number, StringComparer.Ordinal);

        return [.. drafts
            .Where(draft => numbers.ContainsKey(draft.ProfileId ?? string.Empty) && PaysSalary(draft))
            .Select(draft => new PayRunIssue
            {
                StaffMemberId = draft.StaffMemberId,
                Message = S["The salary of these days was already paid by pay statement {0}, and this run pays it again.", numbers[draft.ProfileId ?? string.Empty]],
            })];
    }
}
