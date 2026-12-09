using CrestApps.Core.AI;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.BusinessHours.AI;
using CrestApps.OrchardCore.BusinessHours.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.BusinessHours;

/// <summary>
/// Registers the business hours tools whenever the Orchard Core AI Agent feature is on, and the read-only
/// <c>businessHoursCalendar</c> record kind: the calendar editor posts the weekly schedule as a list of objects the
/// editor replay cannot post, so <c>saveBusinessHoursCalendar</c> writes calendars.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
[Feature(BusinessHoursConstants.Features.BusinessHours)]
public sealed class BusinessHoursAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BusinessHoursAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BusinessHoursAIToolsStartup(IStringLocalizer<BusinessHoursAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveBusinessHoursCalendarTool>(SaveBusinessHoursCalendarTool.TheName)
            .WithTitle(S["Save Business Hours Calendar"])
            .WithDescription(S["Creates or updates a business-hours calendar (time zone, up to two opening windows per weekday, holidays, and special days with their own hours, each with an optional name). Queues, entry points and automated sends that use it follow the change at once, and a calendar may be a dialer profile's calling window, so wider hours or another time zone change when customers are called."])
            .WithCategory(S["Business Hours"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<SaveBusinessHoursScheduleTool>(SaveBusinessHoursScheduleTool.TheName)
            .WithTitle(S["Save Business Hours Schedule"])
            .WithDescription(S["Creates or updates a business-hours calendar (time zone, up to two opening windows per weekday, holidays, and special days with their own hours, each with an optional name). Queues, entry points and automated sends that use it follow the change at once, and a calendar may be a dialer profile's calling window, so wider hours or another time zone change when customers are called."])
            .WithCategory(S["Business Hours"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<DeleteBusinessHoursScheduleTool>(DeleteBusinessHoursScheduleTool.TheName)
            .WithTitle(S["Delete business hours schedule"])
            .WithDescription(S["Deletes a schedule only when nothing uses it."])
            .WithCategory(S["Business Hours"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<CheckBusinessHoursTool>(CheckBusinessHoursTool.TheName)
            .WithTitle(S["Check Business Hours"])
            .WithDescription(S["Tells whether a calendar is open now or at a given date and time. Use it to explain why calls are treated as after hours."])
            .WithCategory(S["Business Hours"])
            .Selectable();

        services.AddAIRecordKind<BusinessHoursSchedule>("businessHoursCalendar", kind => kind
            .WithTitle(S["Business hours calendar"])
            .WithDescription(S["a business-hours calendar (time zone, weekly hours, holidays and special days with their own hours)"])
            .WithPermission(BusinessHoursPermissions.ManageBusinessHoursSchedules)
            .UseCatalogManager<INamedCatalogManager<BusinessHoursSchedule>>()
            .WithProjection(SaveBusinessHoursCalendarTool.DescribeCalendar)
            .ReadOnly(saveWith: SaveBusinessHoursScheduleTool.TheName, deleteWith: DeleteBusinessHoursScheduleTool.TheName));
    }
}
