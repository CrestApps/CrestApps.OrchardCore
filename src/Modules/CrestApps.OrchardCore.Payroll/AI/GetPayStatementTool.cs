using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Shows one person's pay statement line by line, as its page does, without their tax number, account or address.
/// </summary>
internal sealed class GetPayStatementTool : PayRunAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "getPayStatement";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "run": { "type": "string", "description": "The pay run's number, with the person. Use it for a run that is not processed yet, whose statements have no number." },
            "person": { "type": "string", "description": "The person's full name or employee number, with the run." },
            "statement": { "type": "string", "description": "The statement's number, instead of the run and the person." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Shows one person's pay statement, by the pay run and the person or by the statement's number: each earning, deduction and tax with its hours, rate and amount, gross and net pay, how net pay is paid, and time-off balances.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var records = services.GetRequiredService<PayrollAIRecords>();
        PayRun run = null;
        IReadOnlyList<PayStatement> statements;

        if (Read(arguments, "statement") is { } number)
        {
            statements = [.. (await records.ListStatementsAsync(number, cancellationToken)).Take(1)];
        }
        else
        {
            run = await FindRunAsync(arguments, services, cancellationToken);

            if (run is null)
            {
                return "There is no such pay run. Use listPayRuns to find its number.";
            }

            if (Read(arguments, "person") is not { } person)
            {
                return "Say whose statement: give the person's full name or employee number.";
            }

            var (match, error) = await FindPersonAsync(person, run.EmployerId, services, cancellationToken);

            if (error is not null)
            {
                return error;
            }

            statements = [.. (await services.GetRequiredService<IPayRunService>().ListStatementsAsync(run, cancellationToken)).Where(statement => statement.StaffMemberId == match.Profile.StaffMemberId)];

            if (statements.Count == 0)
            {
                return run.CalculatedUtc is null
                    ? $"Pay run {run.Number} is not calculated yet, so {match.Name} has no statement in it. calculatePayRun calculates it."
                    : $"{match.Name} has no statement in pay run {run.Number}. getPayRun shows who has one, and what blocks the run.";
            }
        }

        if (statements.Count == 0)
        {
            return "There is no such pay statement.";
        }

        var codes = await records.ListCodesAsync(cancellationToken);
        var staff = await records.GetStaffAsync(statements.Select(statement => statement.StaffMemberId), cancellationToken);

        return JsonSerializer.Serialize(new
        {
            statements = statements.Select(statement => new
            {
                person = staff.GetValueOrDefault(statement.StaffMemberId)?.DisplayName ?? statement.Snapshot?.EmployeeName,
                employer = statement.Snapshot?.EmployerName,
                run = run?.Number,
                statement = statement.Number,
                status = statement.Status.ToString(),
                periodStart = Day(statement.PeriodStart),
                periodEnd = Day(statement.PeriodEnd),
                payDate = Day(statement.PayDate),
                currency = statement.Currency,
                gross = statement.Gross,
                net = statement.Net,
                lines = PayStatementAnswers.Lines(statement, codes),
                payments = PayStatementAnswers.NumberedPayments(statement),
                balances = PayStatementAnswers.Balances(statement),
                warnings = statement.Warnings,
            }),
        }, JsonOptions);
    }
}
