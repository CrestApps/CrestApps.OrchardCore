using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Shows one pay run as its page does: how far it is, its totals, what blocks it, its inputs and what each person gets.
/// </summary>
internal sealed class GetPayRunTool : PayRunAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "getPayRun";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "run": { "type": "string", "description": "The pay run's number, such as 12." },
            "page": { "type": "integer", "minimum": 1, "description": "The page of people to show, for a run with many." }
          },
          "required": ["run"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Shows one pay run by its number: its period, pay date and status, its totals, what blocks it and its warnings with the names of the people, the hours and amounts entered for it, and the gross pay, taxes, deductions and net pay of each person. A draft run has no amounts until calculatePayRun calculates it.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindRunAsync(arguments, services, cancellationToken) is not { } run)
        {
            return "There is no such pay run. Use listPayRuns to find its number.";
        }

        var records = services.GetRequiredService<PayrollAIRecords>();
        var names = services.GetRequiredService<PayrollNames>();
        var codes = await records.ListCodesAsync(cancellationToken);
        var currency = (await services.GetRequiredService<EmployerStore>().FindByIdAsync(run.EmployerId, cancellationToken))?.Currency;
        var inputs = await services.GetRequiredService<IPayRunInputManager>().ListByRunAsync(run.ItemId, cancellationToken);
        var statements = (await services.GetRequiredService<IPayRunService>().ListStatementsAsync(run, cancellationToken))
            .OrderBy(statement => statement.Snapshot?.EmployeeName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var staff = await records.GetStaffAsync(inputs.Select(input => input.StaffMemberId).Concat(statements.Select(statement => statement.StaffMemberId)), cancellationToken);
        var (blockers, warnings) = await DescribeIssuesAsync(run, services, cancellationToken);
        var page = ReadPage(arguments);

        string NameOf(string staffMemberId)
            => staff.GetValueOrDefault(staffMemberId)?.DisplayName ?? staffMemberId;

        return JsonSerializer.Serialize(new
        {
            run = Describe(run, await names.EmployerAsync(run.EmployerId), await names.ScheduleAsync(run.PayScheduleId)),
            preparedBy = run.PreparedBy,
            totals = run.CalculatedUtc is null ? null : DescribeTotals(run, currency),
            blockers,
            warnings,
            inputs = inputs.Select(input => new
            {
                id = input.ItemId,
                person = NameOf(input.StaffMemberId),
                payCode = codes.GetValueOrDefault(input.PayCodeId)?.Code,
                name = codes.GetValueOrDefault(input.PayCodeId)?.Name,
                date = input.Date is { } date ? Day(date) : null,
                hours = input.Hours,
                rate = input.Rate,
                amount = input.Amount,
                takeHome = input.IsNet ? true : (bool?)null,
                note = input.Note,
            }),
            people = statements.Skip((page - 1) * PageSize).Take(PageSize).Select(statement => new
            {
                person = NameOf(statement.StaffMemberId),
                statement = statement.Number,
                status = statement.Status.ToString(),
                gross = statement.Gross,
                employeeTaxes = PayStatementAnswers.EmployeeTaxes(statement),
                deductions = PayStatementAnswers.Deductions(statement),
                net = statement.Net,
                warnings = statement.Warnings.Count > 0 ? statement.Warnings : null,
                question = statement.Status == PayStatementStatus.Draft && statement.Review is { Status: PayStatementReviewStatus.Questioned } review && review.IsCurrentFor(statement.Net) ? review.Note : null,
            }),
            page,
            morePeople = Math.Max(0, statements.Count - (page * PageSize)),
        }, JsonOptions);
    }
}
