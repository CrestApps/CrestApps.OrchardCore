using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>Projects only the payroll fields needed by the assistant.</summary>
internal abstract class PayRunTool : PayrollAIToolBase
{
    protected static object DescribeRun(PayRun run)
        => new
        {
            id = run.ItemId,
            run.Number,
            run.Title,
            run.EmployerId,
            run.PayScheduleId,
            type = run.Type.ToString(),
            status = run.Status.ToString(),
            run.PeriodStart,
            run.PeriodEnd,
            run.PayDate,
            run.Totals,
        };

    protected static string Outcome(PayRunResult result)
        => JsonSerializer.Serialize(new { result.Succeeded, result.Errors }, JsonOptions);
}

/// <summary>Lists pay runs you may view, newest first. Filter by employer id or status. Use the returned id for run actions.</summary>
internal sealed class ListPayRunsTool : PayRunTool
{
    public const string ToolName = "listPayRuns";

    public override string Name => ToolName;

    public override string Description => "Lists pay runs you may view, newest first. Filter by employer id or status. Use the returned id for run actions.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"status":{"type":"string"},"page":{"type":"integer","minimum":1}},"required":[],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var scope = await services.GetRequiredService<IPayrollScopeService>().GetScopeAsync(user, PayrollPermissions.ViewPayRuns, cancellationToken);
        var employer = Read(arguments, "employerId");
        var status = Read(arguments, "status");

        if (scope.IsEmpty || (employer is not null && !scope.Allows(employer)))
        {
            return "You may not view these pay runs.";
        }

        if (!int.TryParse(Read(arguments, "page") ?? "1", out var page) || page < 1 || page > int.MaxValue / 25)
        {
            return "Give a positive page number.";
        }

        // Pay runs are listed for named employers only, so someone who may view every employer's runs names them all.
        string[] employers = employer is not null
            ? [employer]
            : scope.All
                ? [.. (await services.GetRequiredService<EmployerStore>().ListAsync(cancellationToken)).Select(item => item.ItemId)]
                : [.. scope.EmployerIds];
        var runs = await services.GetRequiredService<IPayRunManager>().ListByEmployersAsync(employers, cancellationToken);
        var matches = runs.Where(item => scope.Allows(item.EmployerId)
            && (employer is null || item.EmployerId == employer)
            && (status is null || string.Equals(item.Status.ToString(), status, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.PayDate)
            .ThenBy(item => item.ItemId, StringComparer.Ordinal)
            .ToList();

        return JsonSerializer.Serialize(new { page, total = matches.Count, runs = matches.Skip((page - 1) * 25).Take(25).Select(DescribeRun) }, JsonOptions);
    }
}

/// <summary>Reads one pay run by id, including approval, warnings, inputs, statement ids and questions raised by staff.</summary>
internal sealed class GetPayRunTool : PayRunTool
{
    public const string ToolName = "getPayRun";

    public override string Name => ToolName;

    public override string Description => "Reads one pay run by id, including approval, warnings, inputs, statement ids and questions raised by staff.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"runId":{"type":"string"}},"required":["runId"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "runId") is not { } id
            || await services.GetRequiredService<IPayRunManager>().FindByIdAsync(id, cancellationToken) is not { } run
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ViewPayRuns, run.EmployerId))
        {
            return "No accessible pay run matches that id.";
        }

        var statements = await services.GetRequiredService<IPayRunService>().ListStatementsAsync(run, cancellationToken);
        var inputs = await services.GetRequiredService<IPayRunInputManager>().ListByRunAsync(run.ItemId, cancellationToken);

        return JsonSerializer.Serialize(new
        {
            run = DescribeRun(run),
            run.ApprovalRequestId,
            issues = run.Issues.Select(issue => new { issue.StaffMemberId, issue.IsBlocker, issue.Message }),
            inputs = inputs.Select(input => new { id = input.ItemId, input.StaffMemberId, input.PayCodeId, input.Date, input.Hours, input.Rate, input.Amount }),
            statements = statements.Where(item => item.EmployerId == run.EmployerId).Select(item => new
            {
                id = item.ItemId,
                item.Number,
                item.StaffMemberId,
                name = item.Snapshot?.EmployeeName,
                item.Currency,
                item.Gross,
                taxes = item.Lines.Where(line => line.Type == PayLineType.Tax && line.Payer != PayLinePayer.Employer).Sum(line => line.Amount),
                item.Net,
                item.Warnings,
                review = item.Review is null ? null : new { status = item.Review.Status.ToString(), current = item.Review.IsCurrentFor(item.Net), item.Review.Note },
            }),
        }, JsonOptions);
    }
}

/// <summary>Reads a statement id from getPayRun. Payment positions start at one. Account and tax identifiers are omitted.</summary>
internal sealed class GetPayStatementTool : PayRunTool
{
    public const string ToolName = "getPayStatement";

    public override string Name => ToolName;

    public override string Description => "Reads a statement id from getPayRun. Payment positions start at one. Account and tax identifiers are omitted.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"statementId":{"type":"string"}},"required":["statementId"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "statementId") is not { } id
            || await services.GetRequiredService<PayStatementStore>().FindByIdAsync(id, cancellationToken) is not { } statement
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ViewPayRuns, statement.EmployerId))
        {
            return "No accessible pay statement matches that id.";
        }

        var payments = new List<object>();

        foreach (var payment in statement.Payments)
        {
            payments.Add(new
            {
                position = payments.Count + 1,
                method = payment.Method.ToString(),
                payment.Amount,
                lastFour = await PayProfileTool.LastFourAsync(services, payment.BankAccountId, cancellationToken),
            });
        }

        return JsonSerializer.Serialize(new
        {
            id = statement.ItemId,
            statement.Number,
            statement.RunId,
            statement.StaffMemberId,
            name = statement.Snapshot?.EmployeeName,
            status = statement.Status.ToString(),
            statement.PayDate,
            statement.Currency,
            statement.Gross,
            statement.Net,
            lines = statement.Lines.Select(line => new { type = line.Type.ToString(), payer = line.Payer.ToString(), line.Description, line.Hours, line.Rate, line.Amount }),
            payments,
        }, JsonOptions);
    }
}

/// <summary>Recalculates gross to net. Omit staffMemberIds for everyone, or give a nonempty list of staff ids.</summary>
internal sealed class CalculatePayRunTool : PayRunTool
{
    public const string ToolName = "calculatePayRun";

    public override string Name => ToolName;

    public override string Description => "Recalculates gross to net. Omit staffMemberIds for everyone, or give a nonempty list of staff ids.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"runId":{"type":"string"},"staffMemberIds":{"type":"array","items":{"type":"string"},"minItems":1}},"required":["runId"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "runId") is not { } id
            || await services.GetRequiredService<IPayRunManager>().FindByIdAsync(id, cancellationToken) is not { } run
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.PreparePayRuns, run.EmployerId))
        {
            return "No accessible pay run matches that id.";
        }

        string[] people = null;

        if (arguments.TryGetValue("staffMemberIds", out var value))
        {
            var array = JsonSerializer.SerializeToElement(value);

            if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() == 0
                || array.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString())))
            {
                return "Nothing was calculated. Give a nonempty list of staff ids or omit it for everyone.";
            }

            people = array.EnumerateArray().Select(item => item.GetString().Trim()).Distinct(StringComparer.Ordinal).ToArray();
        }

        var result = await services.GetRequiredService<IPayRunService>().CalculateAsync(run, user, people, cancellationToken);

        return Outcome(result);
    }
}

/// <summary>Submits a calculated run for approval. The approver decides separately.</summary>
internal sealed class SubmitPayRunTool : PayRunTool
{
    public const string ToolName = "submitPayRun";

    public override string Name => ToolName;

    public override string Description => "Submits a calculated run for approval. The approver decides separately.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"runId":{"type":"string"}},"required":["runId"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "runId") is not { } id
            || await services.GetRequiredService<IPayRunManager>().FindByIdAsync(id, cancellationToken) is not { } run
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.PreparePayRuns, run.EmployerId))
        {
            return "No accessible pay run matches that id.";
        }

        var result = await services.GetRequiredService<IPayRunService>().SubmitAsync(run, user, cancellationToken);

        return Outcome(result);
    }
}

/// <summary>Finalizes an approved run and pays staff. This can move real money. Confirm the employer, run and totals first.</summary>
internal sealed class ProcessPayRunTool : PayRunTool
{
    public const string ToolName = "processPayRun";

    public override string Name => ToolName;

    public override string Description => "Finalizes an approved run and pays staff. This can move real money. Confirm the employer, run and totals first.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"runId":{"type":"string"}},"required":["runId"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "runId") is not { } id
            || await services.GetRequiredService<IPayRunManager>().FindByIdAsync(id, cancellationToken) is not { } run
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ProcessPayRuns, run.EmployerId))
        {
            return "No accessible pay run matches that id.";
        }

        var result = await services.GetRequiredService<IPayRunService>().ProcessAsync(run, user, cancellationToken);

        return Outcome(result);
    }
}

/// <summary>Cancels an unprocessed run with a reason.</summary>
internal sealed class CancelPayRunTool : PayRunTool
{
    public const string ToolName = "cancelPayRun";

    public override string Name => ToolName;

    public override string Description => "Cancels an unprocessed run with a reason.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"runId":{"type":"string"},"reason":{"type":"string"}},"required":["runId","reason"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "runId") is not { } id
            || await services.GetRequiredService<IPayRunManager>().FindByIdAsync(id, cancellationToken) is not { } run
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.PreparePayRuns, run.EmployerId))
        {
            return "No accessible pay run matches that id.";
        }

        if (Read(arguments, "reason") is not { } reason)
        {
            return "Nothing was changed. Give a reason.";
        }

        var result = await services.GetRequiredService<IPayRunService>().CancelAsync(run, reason, cancellationToken);

        return Outcome(result);
    }
}

/// <summary>Voids a pay statement with a reason. Check the statement and payment status first.</summary>
internal sealed class VoidPayStatementTool : PayRunTool
{
    public const string ToolName = "voidPayStatement";

    public override string Name => ToolName;

    public override string Description => "Voids a pay statement with a reason. Check the statement and payment status first.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"statementId":{"type":"string"},"reason":{"type":"string"}},"required":["statementId","reason"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "statementId") is not { } id
            || await services.GetRequiredService<PayStatementStore>().FindByIdAsync(id, cancellationToken) is not { } statement
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.VoidPayStatements, statement.EmployerId))
        {
            return "No accessible pay statement matches that id.";
        }

        if (Read(arguments, "reason") is not { } reason)
        {
            return "Nothing was changed. Give a reason.";
        }

        var result = await services.GetRequiredService<IPayRunService>().VoidStatementAsync(statement, user, reason, cancellationToken);

        return Outcome(result);
    }
}

/// <summary>Pays a final statement payment again. Choose its one-based position and either a check or the original method. This can move real money.</summary>
internal sealed class ReissuePayStatementPaymentTool : PayRunTool
{
    public const string ToolName = "reissuePayStatementPayment";

    public override string Name => ToolName;

    public override string Description => "Pays a final statement payment again. Choose its one-based position and either a check or the original method. This can move real money.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"statementId":{"type":"string"},"position":{"type":"integer","minimum":1},"method":{"type":"string","enum":["check","original"]},"reason":{"type":"string"}},"required":["statementId","position","method","reason"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "statementId") is not { } id
            || await services.GetRequiredService<PayStatementStore>().FindByIdAsync(id, cancellationToken) is not { } statement
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.VoidPayStatements, statement.EmployerId))
        {
            return "No accessible pay statement matches that id.";
        }

        if (Read(arguments, "reason") is not { } reason)
        {
            return "Nothing was changed. Give a reason.";
        }

        if (!int.TryParse(Read(arguments, "position"), out var position) || position < 1 || position > statement.Payments.Count)
        {
            return "Nothing was reissued. Choose a payment position from getPayStatement.";
        }

        var service = services.GetRequiredService<IPayRunService>();

        return Read(arguments, "method") switch
        {
            "check" => Outcome(await service.ReissuePaymentAsync(statement, position - 1, user, reason, NetPayMethod.Check, cancellationToken)),
            "original" => Outcome(await service.ReissuePaymentAsync(statement, position - 1, user, reason, cancellationToken)),
            _ => "Nothing was reissued. Choose check or original.",
        };
    }
}
