using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Workforce.Controllers;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Workforce.AI;

/// <summary>
/// Finds colleagues who can take a worker's shift, checked against availability, other shifts, time off, skills and
/// labor rules.
/// </summary>
public sealed class FindCoverTool : WorkforceAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "workforceFindCover";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "workerName": { "type": "string", "description": "The worker whose shift needs cover." },
            "date": { "type": "string", "description": "The day of the shift, as yyyy-MM-dd." }
          },
          "required": [ "workerName", "date" ],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Finds the colleagues in the same team who can cover a worker's shift on a day, and why the others can't. It doesn't change the schedule.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var date = ReadDate(arguments, "date");
        var workerName = Read(arguments, "workerName");

        if (!date.HasValue || workerName is null)
        {
            return "Give the worker's name and the day as yyyy-MM-dd.";
        }

        var workers = services.GetRequiredService<IStaffMemberManager>();
        var teams = (await services.GetRequiredService<ITeamManager>().GetAllAsync(cancellationToken)).ToList();
        StaffMember absent = null;

        foreach (var team in teams)
        {
            absent ??= (await workers.ListByTeamAsync(team.ItemId, date.Value, cancellationToken)).FirstOrDefault(worker => WorkforceNames.Normalize(worker.DisplayName) == WorkforceNames.Normalize(workerName));
        }

        if (absent is null)
        {
            return $"No one called '{workerName}' works in any team on {date.Value:yyyy-MM-dd}.";
        }

        var shiftService = services.GetRequiredService<IShiftService>();
        var (shift, data) = await FindShiftAsync(services, absent, date.Value, cancellationToken);

        if (shift is null)
        {
            return $"{absent.DisplayName} has no published shift on {date.Value:yyyy-MM-dd}.";
        }

        var canCover = new List<object>();
        var cannotCover = new List<object>();

        foreach (var candidate in await workers.ListByTeamAsync(data.TeamId, date.Value, cancellationToken))
        {
            if (candidate.ItemId == absent.ItemId || candidate.Status != StaffStatus.Active)
            {
                continue;
            }

            var problems = await shiftService.CheckAsync(new ShiftAssignmentContext
            {
                Worker = candidate,
                TeamId = data.TeamId,
                Date = date.Value,
                StartUtc = shift.StartUtc,
                EndUtc = shift.EndUtc,
                PaidMinutes = (int)(shift.EndUtc - shift.StartUtc).TotalMinutes,
            }, cancellationToken);

            if (problems.Count == 0)
            {
                canCover.Add(new { name = candidate.DisplayName });
            }
            else
            {
                cannotCover.Add(new { name = candidate.DisplayName, why = problems[0] });
            }
        }

        return JsonSerializer.Serialize(new
        {
            shift = new { worker = absent.DisplayName, start = Local(shift.Start), end = Local(shift.End) },
            canCover,
            cannotCover,
        }, JsonOptions);
    }

    /// <summary>
    /// Finds the published shift of a worker on a day. The members of its team are the ones who may cover it. The tool's
    /// rule finds it here too.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="worker">The worker.</param>
    /// <param name="date">The day.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The shift and what it holds, or nothing when the worker has no shift that day.</returns>
    internal static async Task<(CalendarEvent Shift, ShiftData Data)> FindShiftAsync(IServiceProvider services, StaffMember worker, DateOnly date, CancellationToken cancellationToken)
    {
        var shifts = await services.GetRequiredService<IShiftService>().ListWorkerShiftsAsync(worker.ItemId, date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(-1), date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(2), cancellationToken);
        var shift = shifts.FirstOrDefault(item => DateOnly.FromDateTime(item.Start) == date);

        return shift is not null && ShiftEvents.TryRead(shift, out var data)
            ? (shift, data)
            : (null, null);
    }
}
