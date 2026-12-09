using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Payroll.AI;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

[Feature(PayrollConstants.Features.PaySetup)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class PaySetupAIToolsStartup(IStringLocalizer<PaySetupAIToolsStartup> S) : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIRecordKind<PayCode>("payCode", kind => kind
            .WithTitle(S["Pay code"])
            .WithDescription(S["An earnings, deduction or contribution code used in payroll."])
            .WithPermission(PayrollPermissions.ManagePaySetup)
            .WithAccessCheck(PayrollRecordAccess.CheckAsync)
            .RequireSaveApproval()
            .UseCatalogManager<IPayCodeManager>()
            .WithProjection(code => new
            {
                id = code.ItemId,
                code.Code,
                code.Name,
                @class = code.Class.ToString(),
                code.Kind,
                code.Multiplier,
                code.PremiumPerHour,
                code.ExportCode,
                code.Enabled,
            })
            .WithInUseCheck(async (provider, code, token) =>
            {
                foreach (var usage in provider.GetServices<IPaySetupUsage>())
                {
                    if ((await usage.GetUsagesAsync(code, token)) is { Count: > 0 } uses)
                    {
                        return string.Join(", ", uses);
                    }
                }

                return null;
            })
            .UseEditorReplay());

        services.AddAIRecordKind<PaySchedule>("paySchedule", kind => kind
            .WithTitle(S["Pay schedule"])
            .WithDescription(S["Pay periods, overtime week, pay dates and adjustments for non-business days."])
            .WithPermission(PayrollPermissions.ManagePaySetup)
            .WithAccessCheck(PayrollRecordAccess.CheckAsync)
            .RequireSaveApproval()
            .UseCatalogManager<IPayScheduleManager>()
            .WithProjection(schedule => new
            {
                id = schedule.ItemId,
                schedule.Name,
                frequency = schedule.Frequency.ToString(),
                schedule.AnchorDate,
                weekStart = schedule.WeekStart.ToString(),
                schedule.SecondPeriodStartDay,
                payDateRule = schedule.PayDateRule.ToString(),
                schedule.PayDateOffsetDays,
                schedule.FirstPayDay,
                schedule.SecondPayDay,
                shift = schedule.NonBusinessDayShift.ToString(),
                schedule.HoursScheduleId,
                schedule.ApprovalLeadDays,
                schedule.Enabled,
                extraPayPeriod = schedule.ExtraPayPeriod.ToString(),
            })
            .WithInUseCheck(async (provider, schedule, token) =>
            {
                foreach (var usage in provider.GetServices<IPaySetupUsage>())
                {
                    if ((await usage.GetUsagesAsync(schedule, token)) is { Count: > 0 } uses)
                    {
                        return string.Join(", ", uses);
                    }
                }

                return null;
            })
            .UseEditorReplay());
    }
}
