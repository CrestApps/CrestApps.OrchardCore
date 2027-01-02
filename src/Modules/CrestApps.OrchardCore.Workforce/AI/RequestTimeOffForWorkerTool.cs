using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Workforce.AI;

/// <summary>
/// Asks for time off for a worker of a team the user manages, or shows what the request would count and do, as the form
/// of the time-off queue does.
/// </summary>
internal sealed class RequestTimeOffForWorkerTool : WorkforceAdminToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "requestTimeOffForWorker";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "workerId": { "type": "string", "description": "The worker's ID. Give this or workerName." },
        "workerName": { "type": "string", "description": "The worker's name. Give this or workerId." },
        "typeName": { "type": "string", "description": "The kind of time off, such as Vacation. When it isn't one of the site's types, the answer lists them." },
        "startDate": { "type": "string", "description": "The first day, as yyyy-MM-dd." },
        "endDate": { "type": "string", "description": "Optional. The last day, as yyyy-MM-dd; the first day when left out." },
        "startTime": { "type": "string", "description": "Optional. For part of one day, when it starts (HH:mm). Needs endTime." },
        "endTime": { "type": "string", "description": "Optional. For part of one day, when it ends (HH:mm). Needs startTime." },
        "reason": { "type": "string", "description": "Optional. Why, as the worker gave it." },
        "checkOnly": { "type": "boolean", "description": "Optional. true only shows what the request would count, what is left afterwards, the shifts it touches and what stands in its way. Nothing is asked for." }
      },
      "required": ["typeName", "startDate"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Asks for time off for a worker of a team the user manages, such as someone who called in sick. The request follows the same rules as one the worker makes: it waits for a decision with decideTimeOffRequest, unless the team's allotment approves it or puts it on the waitlist. Set checkOnly to see the days, the balance and the shifts first.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (worker, workerError) = await WorkforceAdminTools.FindWorkerAsync(services, arguments, cancellationToken);

        if (workerError is not null)
        {
            return workerError;
        }

        var checkOnly = WorkforceAdminTools.ReadBool(arguments, "checkOnly");

        if (checkOnly is null && WorkforceAdminTools.Has(arguments, "checkOnly"))
        {
            return "Nothing was asked for: checkOnly is true or false.";
        }

        var types = (await services.GetRequiredService<ITimeOffTypeManager>().ListEnabledAsync(cancellationToken)).ToList();
        var (input, type, error) = TimeOffRequestArguments.Read(arguments, worker.ItemId, types);

        if (error is not null)
        {
            return error;
        }

        var requests = services.GetRequiredService<ITimeOffRequestService>();
        var preview = await requests.PreviewAsync(input, cancellationToken);

        if (checkOnly == true)
        {
            return WorkforceAdminTools.Json(new
            {
                asked = false,
                worker = new { id = worker.ItemId, name = worker.DisplayName },
                type = type.Name,
                unit = type.Unit.ToString(),
                days = preview.Days.Select(day => new { date = WorkforceAdminTools.Day(day.Date), amount = day.Amount }),
                amount = preview.Amount,
                available = preview.Balance?.Available,
                shiftsOnTheseDays = preview.OverlappingShifts,
                fullDays = preview.FullDates.Select(date => WorkforceAdminTools.Day(date)),
                outcome = preview.Problems.Count > 0 ? null : preview.Outcome.ToString(),
                problems = preview.Problems,
            });
        }

        var result = await requests.SubmitAsync(input, user?.Identity?.Name, cancellationToken);

        if (!result.Succeeded)
        {
            return $"The time off wasn't asked for: {string.Join(" ", result.Errors)}";
        }

        var request = result.Value;

        return WorkforceAdminTools.Json(new
        {
            asked = true,
            id = request.ItemId,
            worker = new { id = worker.ItemId, name = worker.DisplayName },
            type = type.Name,
            unit = type.Unit.ToString(),
            startDate = WorkforceAdminTools.Day(request.StartDate),
            endDate = WorkforceAdminTools.Day(request.EndDate),
            startTime = WorkforceAdminTools.Time(request.StartTime),
            endTime = WorkforceAdminTools.Time(request.EndTime),
            amount = request.Amount,
            status = request.Status.ToString(),
            shiftsOnTheseDays = preview.OverlappingShifts,
            next = request.Status == TimeOffRequestStatus.Pending ? "It waits for a decision with decideTimeOffRequest." : null,
            adminPath = WorkforceAdminTools.GetAdminPath(services, "TimeOff", "Details", new { id = request.ItemId }),
        });
    }
}
