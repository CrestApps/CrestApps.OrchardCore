using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using static CrestApps.OrchardCore.Workforce.AI.WorkforceAdminTools;

namespace CrestApps.OrchardCore.Workforce.AI;

internal sealed class LockTimesheetsTool : WorkforceAdminToolBase
{
    public const string ToolName = "lockTimesheets";

    public override string Name => ToolName;

    public override string Description => "Permanently locks approved timesheets for an ended pay period. Locked timesheets cannot be reopened.";

    protected override Permission Permission => WorkforcePermissions.LockTimesheets;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"calendarId": {"type": "string"}, "periodStart": {"type": "string"}}, "required": ["calendarId", "periodStart"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "calendarId") is not { } id || ReadDate(arguments, "periodStart") is not { } start)
        {
            return "Supply the payroll calendar id and period start date.";
        }

        var locked = await services.GetRequiredService<ITimesheetService>().LockPeriodAsync(id, start, user.Identity.Name, cancellationToken);
        return WorkforceAdminTools.Json(new { locked = locked.Count });
    }
}

internal sealed class RenewTimeClockKioskAddressTool : WorkforceAdminToolBase
{
    public const string ToolName = "renewTimeClockKioskAddress";

    public override string Name => ToolName;

    public override string Description => "Invalidates the old kiosk address. Open the kiosk editor on the same server within five minutes to copy the replacement once.";

    protected override Permission Permission => WorkforcePermissions.ManageTimeClockPolicies;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"id": {"type": "string"}}, "required": ["id"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (user.FindFirstValue(ClaimTypes.NameIdentifier) is not { } userId || Read(arguments, "id") is not { } id ||
            await services.GetRequiredService<ITimeClockKioskManager>().FindByIdAsync(id, cancellationToken) is not { } kiosk)
        {
            return "Kiosk unavailable.";
        }

        var display = services.GetRequiredService<KioskAddressDisplay>();
        var token = await services.GetRequiredService<ITimeClockService>().RenewKioskTokenAsync(kiosk, cancellationToken);
        display.Store(userId, kiosk, token);
        return WorkforceAdminTools.Json(new
        {
            message = "Open the kiosk editor on the same server within five minutes to copy the new address once. If it expires, renew it on the page.",
            editor = GetAdminPath(services, "TimeClockKiosks", "Edit", new { id }),
        });
    }
}

internal sealed class ListPastPayrollExportsTool : WorkforceAdminToolBase
{
    public const string ToolName = "listPastPayrollExports";

    public override string Name => ToolName;

    public override string Description => "Lists retained payroll exports and their permission-checked download links.";

    protected override Permission Permission => PayrollPermissions.ExportPayrollData;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"page": {"type": "integer"}, "pageSize": {"type": "integer"}}, "required": [], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (page, size) = ReadPaging(arguments);
        var (total, items) = await services.GetRequiredService<PayrollExportBatchStore>().PageAsync((page - 1) * size, size, cancellationToken);
        var localClock = services.GetRequiredService<ILocalClock>();
        var rows = new List<object>();

        foreach (var batch in items)
        {
            rows.Add(new
            {
                batch.FileName,
                batch.PeriodStart,
                batch.PeriodEnd,
                batch.RowCount,
                created = await WorkforceAdminTools.LocalAsync(localClock, batch.CreatedUtc),
                download = GetAdminPath(services, "PayrollExport", "Download", new { id = batch.ItemId }),
            });
        }

        return WorkforceAdminTools.Json(new { total, page, items = rows });
    }
}
