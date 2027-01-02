using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// What speaks against processing a run, or voiding or reissuing a payment, and where a run stands once its statements changed.
/// </summary>
public sealed partial class DefaultPayRunService
{
    /// <inheritdoc />
    public async Task<PayRunResult> CheckProcessAsync(PayRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        return Refusal(await FindProcessProblemAsync(run, cancellationToken) ?? await FindCalculationProblemAsync(run, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<PayRunResult> CheckVoidAsync(PayStatement statement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statement);

        return Refusal(await FindVoidProblemAsync(statement, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<PayRunResult> CheckReissueAsync(PayStatement statement, int index, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statement);

        return Refusal(await FindReissueProblemAsync(statement, index, cancellationToken));
    }

    private static PayRunResult Refusal(string problem)
    {
        var result = new PayRunResult();

        if (problem is not null)
        {
            result.Errors.Add(problem);
        }

        return result;
    }

    private async Task<string> FindProcessProblemAsync(PayRun run, CancellationToken cancellationToken)
    {
        if (await YearClosedAsync(run.EmployerId, run.PayDate, cancellationToken))
        {
            return S["The employer's year {0} is closed: reopen it at year end first.", run.PayDate.Year];
        }

        // Processing is also allowed again: the run's lock means a run left processing was stopped half-way.
        return run.Status is PayRunStatus.Approved or PayRunStatus.PartiallyPaid or PayRunStatus.Failed or PayRunStatus.Processing
            ? null
            : S["Only an approved pay run is processed, or one that was partly paid to pay what is left."].Value;
    }

    private async Task<string> FindCalculationProblemAsync(PayRun run, CancellationToken cancellationToken)
    {
        if (run.Status == PayRunStatus.Approved && await InputsChangedAsync(run, cancellationToken))
        {
            return S["The inputs changed since the pay run was calculated: calculate it again, and have it approved again."];
        }

        var stale = await ListStaleAsync(run, cancellationToken);

        return stale.Count == 0
            ? null
            : S["Calculate the run again: {0} had another pay statement finalized after it was calculated.", string.Join(", ", stale)].Value;
    }

    private async Task<string> FindVoidProblemAsync(PayStatement statement, CancellationToken cancellationToken)
    {
        if (!IsFinal(statement))
        {
            return S["Only a final pay statement can be voided."];
        }

        if (await IsHistoryAsync(statement, cancellationToken))
        {
            return S["A statement imported as history can't be voided or paid again."];
        }

        return await YearClosedAsync(statement.EmployerId, statement.PayDate, cancellationToken)
            ? S["The employer's year {0} is closed: its wage statements are prepared. Correct the pay in a new run and amend the wage statement instead.", statement.PayDate.Year].Value
            : null;
    }

    private async Task<string> FindReissueProblemAsync(PayStatement statement, int index, CancellationToken cancellationToken)
    {
        if (!IsFinal(statement) || index < 0 || index >= statement.Payments.Count)
        {
            return S["Only a payment of a final pay statement can be reissued."];
        }

        if (IsNotTried(statement.Payments[index]))
        {
            return S["That payment was not made yet: process the pay run to pay what is left."];
        }

        return await IsHistoryAsync(statement, cancellationToken)
            ? S["A statement imported as history can't be voided or paid again."].Value
            : null;
    }

    private static bool IsFinal(PayStatement statement)
        => statement.Status is PayStatementStatus.Final or PayStatementStatus.Paid && statement.VoidOf is null;

    // A payment that says neither how it went out nor why it didn't was not tried, or the site stopped while it was made.
    // Processing the run tries the same payment again, which can't pay it twice; a new attempt could.
    private static bool IsNotTried(PayStatementPayment payment)
        => string.IsNullOrEmpty(payment.ReferenceId) && string.IsNullOrEmpty(payment.Problem);

    private async Task<bool> IsHistoryAsync(PayStatement statement, CancellationToken cancellationToken)
        => await _runs.FindByIdAsync(statement.RunId, cancellationToken) is { Type: PayRunType.Historical };

    // Until the payment is made again the run has something left to pay, so that processing it can do that if the site stops.
    private async Task<PayRunStatus?> ReopenRunAsync(string runId, CancellationToken cancellationToken)
    {
        if (await _runs.FindByIdAsync(runId, cancellationToken) is not { } run)
        {
            return null;
        }

        var status = run.Status;

        if (status == PayRunStatus.Paid)
        {
            run.Status = PayRunStatus.PartiallyPaid;
            await _runs.UpdateAsync(run, cancellationToken: cancellationToken);
        }

        return status;
    }

    // A run is paid once every statement that counts is, and has something left to pay until then. The observers hear of it
    // when that differs from what they know.
    private async Task SettleRunAsync(string runId, PayRunStatus? known, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await _runs.FindByIdAsync(runId, cancellationToken) is not { Status: PayRunStatus.Paid or PayRunStatus.PartiallyPaid or PayRunStatus.Failed } run)
        {
            return;
        }

        var statements = await OpenStatementsAsync(run, cancellationToken);

        if (statements.Count == 0)
        {
            return;
        }

        var isPaid = statements.TrueForAll(statement => statement.Status == PayStatementStatus.Paid);

        if (isPaid != (run.Status == PayRunStatus.Paid))
        {
            run.Status = isPaid ? PayRunStatus.Paid : PayRunStatus.PartiallyPaid;
            await _runs.UpdateAsync(run, cancellationToken: cancellationToken);
        }

        if (run.Status != known)
        {
            await TellAsync(run, isPaid ? PayRunChangeKind.Paid : PayRunChangeKind.PartiallyPaid, user, null, cancellationToken);
        }
    }
}
