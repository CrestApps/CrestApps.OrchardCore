using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Lists the pay runs of the employers a person may view, with what the pay runs page lists and no amount.
/// </summary>
internal sealed class ListPayRunsTool : PayRunAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "listPayRuns";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "employer": { "type": "string", "description": "An employer's name. Leave out for every employer the user may view." },
            "status": { "type": "string", "enum": ["Draft", "Calculated", "PendingApproval", "Approved", "Processing", "Paid", "PartiallyPaid", "Failed", "Canceled"] },
            "payDateFrom": { "type": "string", "format": "date", "description": "Only runs paid on or after this day, as yyyy-MM-dd." },
            "payDateTo": { "type": "string", "format": "date", "description": "Only runs paid on or before this day, as yyyy-MM-dd." },
            "page": { "type": "integer", "minimum": 1 }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Lists pay runs, newest pay date first: the number, title, employer, pay schedule, type, period, pay date, how far the run is, and how many blockers stop it. It has no amounts; getPayRun does.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!TryReadDay(arguments, "payDateFrom", out var from) || !TryReadDay(arguments, "payDateTo", out var to))
        {
            return "Give the days as yyyy-MM-dd.";
        }

        PayRunStatus? status = null;

        if (Read(arguments, "status") is { } statusText)
        {
            if (!Enum.TryParse<PayRunStatus>(statusText, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return $"There is no status '{statusText}'. Use one of: {string.Join(", ", Enum.GetNames<PayRunStatus>())}.";
            }

            status = parsed;
        }

        var employers = await services.GetRequiredService<PayrollAIRecords>().ListEmployersAsync(user, PayrollPermissions.ViewPayRuns, cancellationToken);

        if (Read(arguments, "employer") is { } employerText)
        {
            employers = PayrollAIRecords.FindEmployer(employers, employerText) is { } employer ? [employer] : [];
        }

        var names = services.GetRequiredService<PayrollNames>();
        var page = ReadPage(arguments);
        var runs = (await services.GetRequiredService<IPayRunManager>().ListByEmployersAsync([.. employers.Select(employer => employer.ItemId)], cancellationToken))
            .Where(run => (status is null || run.Status == status) && (from is null || run.PayDate >= from) && (to is null || run.PayDate <= to))
            .ToList();
        var rows = new List<object>();

        foreach (var run in runs.Skip((page - 1) * PageSize).Take(PageSize))
        {
            rows.Add(Describe(run, await names.EmployerAsync(run.EmployerId), await names.ScheduleAsync(run.PayScheduleId)));
        }

        return JsonSerializer.Serialize(new { total = runs.Count, page, pageSize = PageSize, runs = rows }, JsonOptions);
    }
}
