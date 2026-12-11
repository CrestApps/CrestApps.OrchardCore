using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Portal;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.AI;

internal sealed class ListMyWorkNotificationsTool : WorkforceAIToolBase
{
    public const string ToolName = "listMyWorkNotifications";

    public override string Name => ToolName;

    public override string Description => "Lists your work inbox and notification choices.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"page":{"type":"integer"},"pageSize":{"type":"integer"}},"required":[],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal))
        {
            return "You cannot use My Work.";
        }

        if (await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        var (page, size) = WorkforceAdminTools.ReadPaging(arguments);
        var (total, unread, items) = await services.GetRequiredService<IWorkforceInbox>().PageAsync(worker.ItemId, (page - 1) * size, size, cancellationToken);
        var rows = new List<object>();
        foreach (var item in items.Where(i => i.WorkerId == worker.ItemId))
        {
            rows.Add(new
            {
                kind = item.Kind.ToString(),
                item.Title,
                item.Body,
                read = item.ReadUtc.HasValue,
                created = await WorkforceAdminTools.LocalAsync(services.GetRequiredService<ILocalClock>(), item.CreatedUtc),
            });
        }

        var settings = worker.TryGet<WorkerPortalSettings>(out var stored) ? stored : new WorkerPortalSettings();
        return JsonSerializer.Serialize(new
        {
            total,
            unread,
            page,
            items = rows,
            channels = services.GetServices<IWorkforceNotificationChannel>().Where(c => c.CanBeTurnedOff)
                .Select(c => new { c.Name, enabled = !settings.DisabledChannels.Contains(c.Name) }),
            kinds = WorkNotificationPreferences.Offered.Select(k => new { name = k.ToString(), enabled = !settings.DisabledKinds.Contains(k) }),
            settings.ReminderMinutes,
            settings.QuietStart,
            settings.QuietEnd,
        }, JsonOptions);
    }
}

internal sealed class SaveMyWorkNotificationSettingsTool : WorkforceAIToolBase
{
    public const string ToolName = "saveMyWorkNotificationSettings";

    public override string Name => ToolName;

    public override string Description => "Changes your work notifications. Each supplied list replaces the enabled choices. Omit fields to keep them. Give both quiet times as HH:mm or both empty to clear.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"channels":{"type":"array","items":{"type":"string"}},"kinds":{"type":"array","items":{"type":"string"}},"reminderMinutes":{"enum":[0,15,30,60,120,240]},"quietStart":{"type":"string"},"quietEnd":{"type":"string"}},"required":[],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal))
        {
            return "You cannot use My Work.";
        }

        if (await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        var settings = worker.TryGet<WorkerPortalSettings>(out var stored) ? stored : new WorkerPortalSettings();
        var channels = services.GetServices<IWorkforceNotificationChannel>().Where(c => c.CanBeTurnedOff).ToArray();
        var channelNames = channels.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var kinds = WorkNotificationPreferences.Offered.Select(k => k.ToString()).ToHashSet(StringComparer.Ordinal);
        var enabledChannels = channelNames.Except(settings.DisabledChannels).ToHashSet(StringComparer.Ordinal);
        var enabledKinds = kinds.Except(settings.DisabledKinds.Select(k => k.ToString())).ToHashSet(StringComparer.Ordinal);
        var minutes = settings.ReminderMinutes;
        var start = settings.QuietStart;
        var end = settings.QuietEnd;
        if (arguments.Count == 0 || arguments.Keys.Any(k => !JsonSchema.GetProperty("properties").TryGetProperty(k, out _)) ||
            !ReadChoices(arguments, "channels", channelNames, enabledChannels) || !ReadChoices(arguments, "kinds", kinds, enabledKinds) ||
            arguments.ContainsKey("reminderMinutes") && (!int.TryParse(Read(arguments, "reminderMinutes"), out minutes) || !WorkNotificationPreferences.ValidReminder(minutes)))
        {
            return "Check the available choices with listMyWorkNotifications.";
        }

        if (arguments.ContainsKey("quietStart") || arguments.ContainsKey("quietEnd"))
        {
            if (!arguments.ContainsKey("quietStart") || !arguments.ContainsKey("quietEnd"))
            {
                return "Supply both quiet times.";
            }

            var from = Read(arguments, "quietStart");
            var to = Read(arguments, "quietEnd");
            if (string.IsNullOrEmpty(from) && string.IsNullOrEmpty(to))
            {
                start = end = null;
            }
            else if (TimeOnly.TryParseExact(from, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var a) &&
                TimeOnly.TryParseExact(to, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var b))
            {
                start = a;
                end = b;
            }
            else
            {
                return "Supply both quiet times as HH:mm or clear both.";
            }
        }

        WorkNotificationPreferences.Apply(settings, channels, enabledChannels, enabledKinds, minutes, start, end);
        worker.Put(settings);
        await services.GetRequiredService<IStaffMemberManager>().UpdateAsync(worker, cancellationToken: cancellationToken);
        return "Work notification settings saved.";
    }

    private static bool ReadChoices(AIFunctionArguments arguments, string key, HashSet<string> allowed, HashSet<string> selected)
    {
        if (!arguments.TryGetValue(key, out var raw))
        {
            return true;
        }

        var values = JsonSerializer.SerializeToElement(raw);
        if (values.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        selected.Clear();
        foreach (var value in values.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String || !allowed.Contains(value.GetString()))
            {
                return false;
            }

            selected.Add(value.GetString());
        }

        return true;
    }
}

internal sealed class RenewMyScheduleFeedAddressTool : WorkforceAIToolBase
{
    public const string ToolName = "renewMyScheduleFeedAddress";

    public override string Name => ToolName;

    public override string Description => "Invalidates your old schedule subscription. Open My Work settings to copy the replacement privately.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{},"required":[],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal))
        {
            return "You cannot use My Work.";
        }

        if (await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        await services.GetRequiredService<IWorkerFeedService>().GetTokenAsync(worker, true, cancellationToken);
        return JsonSerializer.Serialize(new { renewed = true, settings = WorkforceAdminTools.GetAdminPath(services, "MyWork", "Settings") }, JsonOptions);
    }
}

internal sealed class ListMyTeamApprovalsTool : WorkforceAIToolBase
{
    public const string ToolName = "listMyTeamApprovals";

    public override string Name => ToolName;

    public override string Description => "Lists up to 50 pending items per approval queue for teams you manage.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{},"required":[],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal))
        {
            return "You cannot use My Work.";
        }

        var scope = await services.GetRequiredService<IWorkforceScopeService>().GetManagedScopeAsync(user, cancellationToken);
        if (!scope.All && scope.TeamIds.Count == 0)
        {
            return "No teams are available for approval.";
        }

        IReadOnlyCollection<string> teams = scope.All ? null : scope.TeamIds.ToArray();
        var rows = new List<object>();
        if (services.GetService<ITimeOffRequestService>() is { } leave && await authorization.AuthorizeAsync(user, WorkforcePermissions.ApproveTimeOff))
        {
            var (_, items) = await leave.PageAsync(new TimeOffRequestQuery { TeamIds = teams, Status = TimeOffRequestStatus.Pending }, 0, 50, cancellationToken);
            rows.AddRange(items.Where(i => scope.Covers(i.TeamId)).Select(i => new { kind = "timeOff", id = i.ItemId, i.WorkerId, i.TeamId }));
        }

        if (services.GetService<IShiftTradeService>() is { } trades && await authorization.AuthorizeAsync(user, WorkforcePermissions.ApproveShiftTrades))
        {
            var (_, items) = await trades.PageAsync(new ShiftTradeQuery { TeamIds = teams, Status = ShiftTradeStatus.Accepted }, 0, 50, cancellationToken);
            rows.AddRange(items.Where(i => scope.Covers(i.TeamId)).Select(i => new { kind = "trade", id = i.ItemId, i.OfferedByWorkerId, i.AcceptedByWorkerId, i.TeamId }));
        }

        if (services.GetService<IOpenShiftService>() is { } shifts && await authorization.AuthorizeAsync(user, WorkforcePermissions.ManageOpenShifts))
        {
            var (_, items) = await shifts.PageAsync(new OpenShiftQuery { TeamIds = teams, Status = OpenShiftStatus.Claimed }, 0, 50, cancellationToken);
            foreach (var shift in items.Where(i => scope.Covers(i.TeamId)))
            {
                rows.AddRange(shift.Claims.Where(c => c.Status == OpenShiftClaimStatus.Pending)
                    .Select(c => new { kind = "claim", id = shift.ItemId, c.WorkerId, shift.TeamId }));
            }
        }

        if (services.GetService<ITimesheetService>() is { } sheets && await authorization.AuthorizeAsync(user, WorkforcePermissions.ApproveTimesheets))
        {
            var page = await sheets.PageAsync(new TimesheetQuery { TeamIds = teams, Statuses = [TimesheetStatus.Submitted] }, 0, 50, cancellationToken);
            rows.AddRange(page.Items.Where(i => scope.Covers(i.TeamId)).Select(i => new { kind = "timesheet", id = i.ItemId, i.WorkerId, i.TeamId }));
            var attendance = services.GetRequiredService<IAttendanceService>();
            var corrections = await attendance.ListPendingCorrectionsAsync(teams, null, cancellationToken);
            rows.AddRange(corrections.Where(i => scope.Covers(i.TeamId)).Take(50).Select(i => new { kind = "correction", id = i.ItemId, i.WorkerId, i.TeamId }));
            var exceptions = await attendance.PageAsync(new AttendanceQuery { TeamIds = teams, Status = AttendanceExceptionStatus.Open }, 0, 50, cancellationToken);
            rows.AddRange(exceptions.Items.Where(i => scope.Covers(i.TeamId)).Select(i => new { kind = "attendance", id = i.ItemId, i.WorkerId, i.TeamId }));
        }

        return JsonSerializer.Serialize(new { items = rows, limitPerQueue = 50 }, JsonOptions);
    }
}

internal sealed class SaveWorkerSchedulingPreferencesTool : WorkforceAIToolBase
{
    public const string ToolName = "saveWorkerSchedulingPreferences";

    public override string Name => ToolName;

    public override string Description => "Updates weekly minimum and maximum hours, daily maximum and weekly availability for a managed worker. Omitted fields stay unchanged. Availability replaces all lines, for example Tuesday 08:00-12:00 preferred.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"workerId":{"type":"string"},"minHoursPerWeek":{"type":["number","null"]},"maxHoursPerWeek":{"type":["number","null"]},"maxHoursPerDay":{"type":["number","null"]},"availability":{"type":"string"}},"required":["workerId"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.ManageWorkers) ||
            string.IsNullOrWhiteSpace(Read(arguments, "workerId")) || arguments.Count < 2 ||
            arguments.Keys.Any(k => !JsonSchema.GetProperty("properties").TryGetProperty(k, out _)))
        {
            return "Choose a worker you manage and supply scheduling preferences.";
        }

        var (worker, error) = await WorkforceAdminTools.FindWorkerAsync(services, user, arguments, cancellationToken);
        if (error != null)
        {
            return error;
        }

        if (!Hours("minHoursPerWeek", worker.MinHoursPerWeek, 168, out var min) ||
            !Hours("maxHoursPerWeek", worker.MaxHoursPerWeek, 168, out var max) ||
            !Hours("maxHoursPerDay", worker.MaxHoursPerDay, 24, out var daily) || min > max)
        {
            return "Check the daily and weekly limits and keep the minimum at or below the maximum.";
        }

        if (arguments.ContainsKey("availability"))
        {
            var errors = new List<string>();
            var windows = AvailabilityFormat.Read(Read(arguments, "availability") ?? string.Empty, errors);
            if (errors.Count > 0)
            {
                return "Check the availability lines.";
            }

            worker.Availability = windows;
        }

        worker.MinHoursPerWeek = min;
        worker.MaxHoursPerWeek = max;
        worker.MaxHoursPerDay = daily;
        await services.GetRequiredService<IStaffMemberManager>().UpdateAsync(worker, cancellationToken: cancellationToken);
        return "Scheduling preferences saved.";

        bool Hours(string name, decimal? previous, decimal limit, out decimal? result)
        {
            result = previous;
            if (!arguments.TryGetValue(name, out var raw))
            {
                return true;
            }

            var value = JsonSerializer.SerializeToElement(raw);
            if (value.ValueKind == JsonValueKind.Null)
            {
                result = null;
                return true;
            }

            if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var hours) || hours < 0 || hours > limit)
            {
                return false;
            }

            result = hours;
            return true;
        }
    }
}
