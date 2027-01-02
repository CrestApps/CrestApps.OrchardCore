using System.Globalization;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Says what a call pays, cancels or takes back, with the people and the amounts, before a person allows it. The access rule
/// of each tool, which runs first, checks the employer and asks for the person's password.
/// </summary>
internal sealed class PayRunCallDescriber : IAIToolCallDescriber
{
    private readonly PayrollAIRecords _records;
    private readonly PayrollNames _names;
    private readonly EmployerStore _employers;
    private readonly IPayRunService _runs;
    private readonly PayRunInputService _inputs;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayRunCallDescriber"/> class.
    /// </summary>
    /// <param name="records">The records of payroll.</param>
    /// <param name="names">The names of payroll's records.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="runs">The pay run service.</param>
    /// <param name="inputs">The pay run inputs.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayRunCallDescriber(
        PayrollAIRecords records,
        PayrollNames names,
        EmployerStore employers,
        IPayRunService runs,
        PayRunInputService inputs,
        IStringLocalizer<PayRunCallDescriber> stringLocalizer)
    {
        _records = records;
        _names = names;
        _employers = employers;
        _runs = runs;
        _inputs = inputs;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        if (toolName is VoidPayStatementTool.ToolName or ReissuePayStatementPaymentTool.ToolName)
        {
            if (await PayRunAIToolBase.FindStatementAsync(arguments, arguments.Services, cancellationToken) is not { } statement)
            {
                return S["This will be refused: there is no such pay statement."];
            }

            return toolName == VoidPayStatementTool.ToolName
                ? await DescribeVoidAsync(arguments, statement, cancellationToken)
                : await DescribeReissueAsync(arguments, statement, cancellationToken);
        }

        if (await PayRunAIToolBase.FindRunAsync(arguments, arguments.Services, cancellationToken) is not { } run)
        {
            return S["This will be refused: there is no such pay run."];
        }

        return toolName switch
        {
            ProcessPayRunTool.ToolName => await DescribeProcessAsync(arguments.Services, run, cancellationToken),
            CancelPayRunTool.ToolName => await DescribeCancelAsync(run, cancellationToken),
            DeletePayRunInputTool.ToolName => await DescribeDeleteInputAsync(arguments, run, cancellationToken),
            _ => null,
        };
    }

    private async Task<string> DescribeProcessAsync(IServiceProvider services, PayRun run, CancellationToken cancellationToken)
    {
        if (run.Status == PayRunStatus.PendingApproval)
        {
            var approvers = await PayRunApprovers.ListAsync(services, run, cancellationToken);

            return approvers.Count == 0
                ? S["This will be refused: pay run {0} still waits for approval.", run.Number]
                : S["This will be refused: pay run {0} still waits for approval by one of: {1}.", run.Number, AIToolCallText.Names(approvers)];
        }

        if (run.Status is not (PayRunStatus.Approved or PayRunStatus.PartiallyPaid or PayRunStatus.Failed or PayRunStatus.Processing))
        {
            return run.IsOpen
                ? S["This will be refused: pay run {0} is not approved yet.", run.Number]
                : S["This will be refused: pay run {0} was paid or cancelled already.", run.Number];
        }

        if (Problem(await _runs.CheckProcessAsync(run, cancellationToken)) is { } problem)
        {
            return problem;
        }

        var employer = await _names.EmployerAsync(run.EmployerId);
        var currency = (await _employers.FindByIdAsync(run.EmployerId, cancellationToken))?.Currency;
        var payDate = Day(run.PayDate);

        if (run.Status == PayRunStatus.Approved)
        {
            return S.Plural(
                run.Totals.Statements,
                "Process pay run {1} of {2} and pay 1 person {3} net, with the pay date {4}. It costs {5} with taxes and contributions. The pay statement becomes final.",
                "Process pay run {1} of {2} and pay {0} people {3} net, with the pay date {4}. It costs {5} with taxes and contributions. The pay statements become final.",
                run.Number,
                employer,
                AIToolCallText.Money(run.Totals.Net, currency),
                payDate,
                AIToolCallText.Money(run.Totals.CashNeeded, currency));
        }

        // What a first time made final, or what it left: a payment with a reference went out.
        var left = (await _runs.ListStatementsAsync(run, cancellationToken))
            .Where(statement => statement.VoidOf is null && statement.Status != PayStatementStatus.Voided)
            .SelectMany(statement => statement.Payments)
            .Where(payment => string.IsNullOrEmpty(payment.ReferenceId) && payment.Amount > 0)
            .ToList();

        return S.Plural(
            left.Count,
            "Pay what is left of pay run {1} of {2}: 1 payment, {3}.",
            "Pay what is left of pay run {1} of {2}: {0} payments, {3}.",
            run.Number,
            employer,
            AIToolCallText.Money(left.Sum(payment => payment.Amount), currency));
    }

    private async Task<string> DescribeCancelAsync(PayRun run, CancellationToken cancellationToken)
    {
        if (!PayRunStatuses.Transitions.CanMove(run.Status, PayRunStatus.Canceled))
        {
            return S["This will be refused: pay run {0} was processed or cancelled already.", run.Number];
        }

        var employer = await _names.EmployerAsync(run.EmployerId);
        var period = S["{0} to {1}", Day(run.PeriodStart), Day(run.PeriodEnd)].Value;

        if (run.CalculatedUtc is null || run.Totals.Statements == 0)
        {
            return S["Cancel pay run {0} of {1} for {2}. It can't be opened again.", run.Number, employer, period];
        }

        var currency = (await _employers.FindByIdAsync(run.EmployerId, cancellationToken))?.Currency;

        return S.Plural(
            run.Totals.Statements,
            "Cancel pay run {1} of {2} for {3}, which would pay 1 person {4} net. Nobody is paid by it, and it can't be opened again.",
            "Cancel pay run {1} of {2} for {3}, which would pay {0} people {4} net. Nobody is paid by it, and it can't be opened again.",
            run.Number,
            employer,
            period,
            AIToolCallText.Money(run.Totals.Net, currency));
    }

    private async Task<string> DescribeDeleteInputAsync(AIFunctionArguments arguments, PayRun run, CancellationToken cancellationToken)
    {
        if (!run.IsOpen)
        {
            return S["This will be refused: pay run {0} was processed or cancelled, and keeps its inputs.", run.Number];
        }

        if (await _inputs.FindAsync(run, PayrollAIToolBase.Read(arguments, "input"), cancellationToken) is not { } input)
        {
            return S["This will be refused: pay run {0} has no such input.", run.Number];
        }

        var person = await _names.StaffAsync(input.StaffMemberId);
        var code = (await _records.ListCodesAsync(cancellationToken)).GetValueOrDefault(input.PayCodeId ?? string.Empty)?.Name ?? input.PayCodeId;
        var currency = (await _employers.FindByIdAsync(run.EmployerId, cancellationToken))?.Currency;
        var what = input.Amount is { } amount
            ? S["{0} of {1}", code, AIToolCallText.Money(amount, currency)].Value
            : S["{0} of {1} hours", code, (input.Hours ?? 0).ToString("0.##", CultureInfo.CurrentCulture)].Value;

        return run.Status is PayRunStatus.PendingApproval or PayRunStatus.Approved
            ? S["Remove {0} for {1} from pay run {2}. The run needs approval again.", what, person, run.Number]
            : S["Remove {0} for {1} from pay run {2}.", what, person, run.Number];
    }

    private async Task<string> DescribeVoidAsync(AIFunctionArguments arguments, PayStatement statement, CancellationToken cancellationToken)
    {
        if (statement.Status is not (PayStatementStatus.Final or PayStatementStatus.Paid) || statement.VoidOf is not null)
        {
            return S["This will be refused: pay statement {0} is not final, or was voided already.", statement.Number];
        }

        if (Problem(await _runs.CheckVoidAsync(statement, cancellationToken)) is { } problem)
        {
            return problem;
        }

        return PayrollAIToolBase.Read(arguments, "reason") is { } reason
            ? S["Void pay statement {0} of {1}, paid {2}: {3} gross, {4} net. Payments that didn't go out yet are stopped. It can't be undone. Reason: {5}", statement.Number, statement.Snapshot?.EmployeeName, Day(statement.PayDate), AIToolCallText.Money(statement.Gross, statement.Currency), AIToolCallText.Money(statement.Net, statement.Currency), reason]
            : S["This will be refused: no reason is given for the void."];
    }

    private async Task<string> DescribeReissueAsync(AIFunctionArguments arguments, PayStatement statement, CancellationToken cancellationToken)
    {
        if (statement.Status is not (PayStatementStatus.Final or PayStatementStatus.Paid) || statement.VoidOf is not null)
        {
            return S["This will be refused: pay statement {0} is not final, or was voided.", statement.Number];
        }

        if (PayrollAIToolBase.Read(arguments, "reason") is not { } reason)
        {
            return S["This will be refused: no reason is given to pay again."];
        }

        var (index, error) = ReissuePayStatementPaymentTool.FindPayment(arguments, statement);

        if (error is not null)
        {
            return S["This will be refused: no payment of pay statement {0} that can be paid again is named.", statement.Number];
        }

        if (Problem(await _runs.CheckReissueAsync(statement, index, cancellationToken)) is { } problem)
        {
            return problem;
        }

        var payment = statement.Payments[index];
        var amount = AIToolCallText.Money(payment.Amount, statement.Currency);
        var isCheck = payment.Method == NetPayMethod.Check;
        var byCheck = isCheck || bool.TryParse(PayrollAIToolBase.Read(arguments, "byCheck"), out var asked) && asked;
        var person = statement.Snapshot?.EmployeeName;
        // A payment that failed never went out, so there is nothing to stop.
        string sentence = (string.IsNullOrEmpty(payment.ReferenceId), isCheck, byCheck) switch
        {
            (true, _, true) => S["Pay the {0} of {1} on pay statement {2} by check. It did not go out before.", amount, person, statement.Number],
            (true, _, _) => S["Deposit the {0} of {1} on pay statement {2}, or pay it by check when the bank account can't be paid any more. It did not go out before.", amount, person, statement.Number],
            (_, true, _) => S["Stop the check of {0} to {1} on pay statement {2}, and pay it again by check.", amount, person, statement.Number],
            (_, _, true) => S["Stop the deposit of {0} to {1} on pay statement {2}, and pay it again by check.", amount, person, statement.Number],
            _ => S["Stop the deposit of {0} to {1} on pay statement {2}, and deposit it again, or pay it by check when the bank account can't be paid any more.", amount, person, statement.Number],
        };

        return sentence + " " + S["Reason: {0}", reason];
    }

    // The service says in its own words what it would refuse, so the card and the answer never differ.
    private string Problem(PayRunResult check)
        => check.Succeeded ? null : S["This will be refused: {0}", string.Join(" ", check.Errors)].Value;

    private static string Day(DateOnly day)
        => day.ToString("d", CultureInfo.CurrentCulture);
}
