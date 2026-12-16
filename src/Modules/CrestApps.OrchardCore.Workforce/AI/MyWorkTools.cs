using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Workforce.Controllers;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Portal;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.AI;

internal sealed class GetMyTimesheetTool : WorkforceAIToolBase
{
    public const string ToolName = "getMyTimesheet";

    public override string Name => ToolName;

    public override string Description => "Reads your timesheet for the period containing date (yyyy-MM-dd), or today.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"date": {"type": "string"}}, "required": [], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal) ||
            !await authorization.AuthorizeAsync(user, WorkforcePermissions.PunchTime) ||
            await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        var date = ReadDate(arguments, "date");
        if (arguments.ContainsKey("date") && date is null)
        {
            return "Use yyyy-MM-dd for the date.";
        }

        var result = await services.GetRequiredService<ITimesheetService>().GetForDateAsync(worker,
            date ?? await PlanningOptions.TodayAsync(services.GetRequiredService<ILocalClock>()), cancellationToken);
        if (!result.Succeeded || result.Value.WorkerId != worker.ItemId)
        {
            return "No timesheet is available for this date.";
        }

        var model = await services.GetRequiredService<TimesheetViews>().BuildAsync(result.Value, worker, cancellationToken);
        var current = model.Timesheet;
        return JsonSerializer.Serialize(new
        {
            id = current.ItemId,
            current.PeriodStart,
            current.PeriodEnd,
            status = current.Status.ToString(),
            current.TotalHours,
            current.OpenExceptions,
            model.TimeZoneId,
            days = model.Days.Select(day => new
            {
                day.Date,
                punches = day.Punches.Select(punch => new { kind = punch.Kind.ToString(), time = WorkforceAdminTools.InZone(punch.Utc, model.TimeZoneId) }),
                exceptions = day.Exceptions.Select(item => new { kind = item.Kind.ToString(), status = item.Status.ToString() }),
            }),
        }, JsonOptions);
    }
}

internal sealed class SubmitMyTimesheetTool : WorkforceAIToolBase
{
    public const string ToolName = "submitMyTimesheet";

    public override string Name => ToolName;

    public override string Description => "Submits your timesheet. Ask the worker to confirm that the hours are complete and correct before setting attest to true.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"id": {"type": "string"}, "attest": {"type": "boolean"}}, "required": ["id", "attest"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal) ||
            !await authorization.AuthorizeAsync(user, WorkforcePermissions.PunchTime) ||
            await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        if (!bool.TryParse(Read(arguments, "attest"), out var attest) || !attest)
        {
            return MyTimeController.Attestation + " Please confirm this statement before submitting.";
        }

        var sheets = services.GetRequiredService<ITimesheetService>();
        if (Read(arguments, "id") is not { } id || await sheets.FindAsync(id, cancellationToken) is not { } sheet || sheet.WorkerId != worker.ItemId)
        {
            return "Timesheet unavailable.";
        }

        var result = await sheets.SubmitAsync(id, MyTimeController.Attestation, user.Identity.Name, cancellationToken);
        return result.Succeeded ? "Timesheet submitted." : string.Join(" ", result.Errors);
    }
}

internal sealed class RequestPunchCorrectionTool : WorkforceAIToolBase
{
    public const string ToolName = "requestPunchCorrection";

    public override string Name => ToolName;

    public override string Description => "Asks your manager to add a missed punch. Give the kind, date (yyyy-MM-dd), local work time (HH:mm) and reason.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"kind": {"type": "string"}, "date": {"type": "string"}, "time": {"type": "string"}, "reason": {"type": "string"}}, "required": ["kind", "date", "time", "reason"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal) ||
            !await authorization.AuthorizeAsync(user, WorkforcePermissions.PunchTime) ||
            await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        if (ReadDate(arguments, "date") is not { } date ||
            !TimeOnly.TryParseExact(Read(arguments, "time"), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ||
            !Enum.TryParse<TimePunchKind>(Read(arguments, "kind"), true, out var kind) || !Enum.IsDefined(kind) ||
            Read(arguments, "reason") is not { } reason)
        {
            return "Give a date, time, reason and punch kind. Available kinds are " + string.Join(", ", Enum.GetNames<TimePunchKind>());
        }

        var sheets = services.GetRequiredService<ITimesheetService>();
        var sheet = await sheets.GetForDateAsync(worker, date, cancellationToken);
        if (!sheet.Succeeded || sheet.Value.WorkerId != worker.ItemId)
        {
            return "Timesheet unavailable.";
        }

        var zone = (await sheets.CalculateAsync(sheet.Value.ItemId, cancellationToken)).Calculation?.TimeZoneId;
        var result = await services.GetRequiredService<IAttendanceService>().RequestCorrectionAsync(worker, kind,
            CalendarTime.ToUtc(date.ToDateTime(time), zone ?? "UTC"), reason, cancellationToken);
        return result.Succeeded ? "Correction requested." : string.Join(" ", result.Errors);
    }
}

internal sealed class ListMyTimeOffRequestsTool : WorkforceAIToolBase
{
    public const string ToolName = "listMyTimeOffRequests";

    private const int MaxRequests = 50;

    public override string Name => ToolName;

    public override string Description => "Lists up to 50 of your own time off requests with the kind of time off, dates, amount and its unit, status and id, and how many there are in all.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {}, "required": [], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal) ||
            !await authorization.AuthorizeAsync(user, WorkforcePermissions.RequestTimeOff) ||
            await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        return await ListAsync(services, worker.ItemId, cancellationToken);
    }

    /// <summary>
    /// Lists a worker's newest requests with the kind of time off by name and what its amount counts.
    /// </summary>
    internal static async Task<string> ListAsync(IServiceProvider services, string workerId, CancellationToken cancellationToken)
    {
        var (total, items) = await services.GetRequiredService<ITimeOffRequestService>().PageAsync(new TimeOffRequestQuery { WorkerId = workerId }, 0, MaxRequests, cancellationToken);
        var types = (await services.GetRequiredService<ITimeOffTypeManager>().GetAllAsync(cancellationToken)).ToDictionary(type => type.ItemId, StringComparer.Ordinal);
        var requests = items.Where(item => item.WorkerId == workerId).Select(item =>
        {
            var type = types.GetValueOrDefault(item.TypeId ?? string.Empty);

            return new
            {
                id = item.ItemId,
                type = type?.Name,
                item.StartDate,
                item.EndDate,
                item.Amount,
                unit = type?.Unit.ToString(),
                status = item.Status.ToString(),
            };
        }).ToList();

        return JsonSerializer.Serialize(new { total, truncated = total > requests.Count, requests }, JsonOptions);
    }
}

internal sealed class CancelMyTimeOffRequestTool : WorkforceAIToolBase
{
    public const string ToolName = "cancelMyTimeOffRequest";

    public override string Name => ToolName;

    public override string Description => "Lists your requests when id is omitted. With an id, withdraws or cancels your own request.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"id": {"type": "string"}}, "required": [], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal) ||
            !await authorization.AuthorizeAsync(user, WorkforcePermissions.RequestTimeOff) ||
            await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        if (!arguments.ContainsKey("id"))
        {
            return await ListMyTimeOffRequestsTool.ListAsync(services, worker.ItemId, cancellationToken);
        }

        var manager = services.GetRequiredService<ITimeOffRequestService>();
        if (Read(arguments, "id") is not { } id || await manager.FindAsync(id, cancellationToken) is not { } request || request.WorkerId != worker.ItemId)
        {
            return "Request unavailable.";
        }

        var result = await manager.CancelAsync(id, user.Identity.Name, $"Canceled by {worker.DisplayName}", cancellationToken);
        return result.Succeeded ? "Request cancelled." : string.Join(" ", result.Errors);
    }
}
