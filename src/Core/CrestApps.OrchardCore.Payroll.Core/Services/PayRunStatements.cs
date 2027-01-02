using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <content>
/// What a calculation writes on a statement, and what other features report about the run.
/// </content>
public sealed partial class DefaultPayRunService
{
    private async Task FillAsync(
        PayStatement statement,
        PayRun run,
        EmployeePayProfile profile,
        PayCalculationContext context,
        StaffMember staffMember,
        Employer employer,
        CancellationToken cancellationToken)
    {
        statement.RunId = run.ItemId;
        statement.ProfileId = profile.ItemId;
        statement.StaffMemberId = profile.StaffMemberId;
        statement.EmployerId = run.EmployerId;
        statement.PayDate = run.PayDate;
        statement.PeriodStart = run.PeriodStart;
        statement.PeriodEnd = run.PeriodEnd;
        statement.Currency = context.Currency;
        statement.Lines = [.. context.Lines];
        statement.Payments = [.. context.Payments];
        statement.Warnings = [.. context.Warnings];
        statement.Gross = context.Gross;
        statement.Net = context.Round(context.Net);
        statement.Status = PayStatementStatus.Draft;
        statement.ModifiedUtc = _clock.UtcNow;
        statement.Snapshot = new PayStatementSnapshot
        {
            EmployeeName = string.IsNullOrEmpty(profile.LegalName) ? staffMember?.DisplayName : profile.LegalName,
            EmployeeNumber = staffMember?.EmployeeNumber,
            TaxIdHint = profile.TaxId?.Hint,
            EmployerName = employer?.PrintedName,
        };
        statement.Balances = [.. await BalancesAsync(profile.StaffMemberId, run.PayDate, cancellationToken)];
    }

    // The balances a statement shows, such as time off, from every source.
    private async Task<IReadOnlyList<PayStatementBalance>> BalancesAsync(string staffMemberId, DateOnly payDate, CancellationToken cancellationToken)
    {
        var balances = new List<PayStatementBalance>();

        foreach (var source in _services.GetServices<IPayStatementBalanceSource>())
        {
            balances.AddRange(await source.GetBalancesAsync(staffMemberId, payDate, cancellationToken));
        }

        return balances;
    }

    // What other features know that stops the run or needs a look, such as a time sheet that is late.
    private async Task<IReadOnlyList<PayRunIssue>> IssuesOfSourcesAsync(PayRunIssueContext context, CancellationToken cancellationToken)
    {
        var issues = new List<PayRunIssue>();

        foreach (var source in _services.GetServices<IPayRunIssueSource>())
        {
            issues.AddRange(await source.GetIssuesAsync(context, cancellationToken));
        }

        return issues;
    }
}
