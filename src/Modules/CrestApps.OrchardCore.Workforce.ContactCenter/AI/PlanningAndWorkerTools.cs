using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Workforce.ContactCenter.Indexes;
using CrestApps.OrchardCore.Workforce.ContactCenter.Models;
using CrestApps.OrchardCore.Workforce.ContactCenter.Services;
using CrestApps.OrchardCore.Workforce.ContactCenter.Services.Forecasting;
using CrestApps.OrchardCore.Workforce.ContactCenter.Services.Intraday;
using CrestApps.OrchardCore.Workforce.Portal;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSql;
using static CrestApps.OrchardCore.Workforce.ContactCenter.AI.ContactCenterWorkforceTools;

namespace CrestApps.OrchardCore.Workforce.ContactCenter.AI;

internal sealed class CreateForecastTool : ContactCenterWorkforceToolBase
{
    public const string ToolName = "createForecast";

    public override string Name => ToolName;

    public override string Description => "Builds a draft forecast for a planning group from its history. Give a start date, 1 to 13 weeks and a forecast model.";

    protected override Permission Permission => WorkforcePermissions.ManageForecasts;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"planningGroupId": {"type": "string"}, "fromDate": {"type": "string"}, "weeks": {"type": "integer"}, "model": {"type": "string"}}, "required": ["planningGroupId", "fromDate", "weeks", "model"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "planningGroupId") is not { } group || ReadDate(arguments, "fromDate") is not { } start ||
            ReadInt(arguments, "weeks") is not { } weeks || weeks is < 1 or > 13 || start.Year is 1 or 9999 ||
            !TryParseEnum<ForecastModelKind>(Read(arguments, "model"), out var model))
        {
            return "Supply a group, date, weeks and model. Models are " + string.Join(", ", Enum.GetNames<ForecastModelKind>());
        }

        var result = await services.GetRequiredService<ForecastService>().CreateAsync(group, start, start.AddDays(weeks * 7 - 1), model, user.Identity.Name, cancellationToken);
        if (!result.Succeeded)
        {
            return string.Join(" ", result.Errors);
        }

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        return ToJson(new { id = result.Value.ItemId });
    }
}

internal sealed class ActivateForecastTool : ContactCenterWorkforceToolBase
{
    public const string ToolName = "activateForecast";

    public override string Name => ToolName;

    public override string Description => "Activates a forecast and replaces team coverage used for scheduling.";

    protected override Permission Permission => WorkforcePermissions.ManageForecasts;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"id": {"type": "string"}}, "required": ["id"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ForecastService>();
        if (Read(arguments, "id") is not { } id || await service.FindAsync(id, cancellationToken) is not { } forecast)
        {
            return "Forecast unavailable.";
        }

        var errors = await service.ActivateAsync(forecast, cancellationToken);
        if (errors.Count > 0)
        {
            return string.Join(" ", errors);
        }

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        return "Forecast activated.";
    }
}

internal sealed class DeleteForecastTool : ContactCenterWorkforceToolBase
{
    public const string ToolName = "deleteForecast";

    public override string Name => ToolName;

    public override string Description => "Deletes the selected forecast.";

    protected override Permission Permission => WorkforcePermissions.ManageForecasts;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"id": {"type": "string"}}, "required": ["id"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ForecastService>();
        if (Read(arguments, "id") is not { } id || await service.FindAsync(id, cancellationToken) is not { } forecast)
        {
            return "Forecast unavailable.";
        }

        service.Remove(forecast);
        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        return "Forecast deleted.";
    }
}

internal sealed class AdjustForecastTool : ContactCenterWorkforceToolBase
{
    public const string ToolName = "adjustForecast";

    public override string Name => ToolName;

    public override string Description => "Changes forecast volume by a signed percentage over an inclusive date range.";

    protected override Permission Permission => WorkforcePermissions.ManageForecasts;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"id": {"type": "string"}, "fromDate": {"type": "string"}, "toDate": {"type": "string"}, "percent": {"type": "number"}, "note": {"type": "string"}}, "required": ["id", "fromDate", "toDate", "percent"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ForecastService>();
        if (Read(arguments, "id") is not { } id || await service.FindAsync(id, cancellationToken) is not { } forecast)
        {
            return "Forecast unavailable.";
        }

        if (ReadDate(arguments, "fromDate") is not { } start || ReadDate(arguments, "toDate") is not { } end || end < start ||
            !double.TryParse(Read(arguments, "percent"), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent) || !double.IsFinite(percent))
        {
            return "Supply a date range and percentage.";
        }

        var errors = await service.AdjustAsync(forecast, new ForecastAdjustment
        {
            FromDate = start,
            ToDate = end,
            Percent = percent,
            Note = Read(arguments, "note"),
            By = user.Identity.Name,
        }, cancellationToken);
        if (errors.Count > 0)
        {
            return string.Join(" ", errors);
        }

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        return "Forecast adjusted.";
    }
}

internal sealed class RecalculateAdherenceDayTool : ContactCenterWorkforceToolBase
{
    public const string ToolName = "recalculateAdherenceDay";

    public override string Name => ToolName;

    public override string Description => "Recomputes and saves one managed worker’s adherence for a date.";

    protected override Permission Permission => WorkforcePermissions.ManageAdherence;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"workerId": {"type": "string"}, "date": {"type": "string"}}, "required": ["workerId", "date"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "workerId") is not { } id || ReadDate(arguments, "date") is not { } date ||
            await services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(id, cancellationToken) is not { } worker ||
            !await services.GetRequiredService<IWorkforceScopeService>().ManagesWorkerAsync(user, worker, cancellationToken))
        {
            return "Choose a worker you manage and a date.";
        }

        if (await services.GetRequiredService<AdherenceService>().SaveDayAsync(worker, date, cancellationToken) is null)
        {
            return "No adherence day was saved.";
        }

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        return "Adherence recalculated.";
    }
}

internal sealed class GetMyAdherenceTool : ContactCenterWorkforceToolBase
{
    public const string ToolName = "getMyAdherence";

    public override string Name => ToolName;

    public override string Description => "Reads your latest saved adherence days with scheduled work.";

    protected override Permission Permission => WorkforcePermissions.UseWorkforcePortal;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {}, "required": [], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        var days = await services.GetRequiredService<ISession>().Query<AdherenceDay, AdherenceDayIndex>(
            index => index.WorkerId == worker.ItemId, collection: WorkforceConstants.CollectionName)
            .OrderByDescending(index => index.Date).Take(42).ListAsync(cancellationToken);
        return ToJson(days.Where(day => day.WorkerId == worker.ItemId && day.ScheduledSeconds > 0).Take(14)
            .Select(day => new { day.Date, day.TimeZoneId, day.ScheduledSeconds, day.InAdherenceSeconds, day.ExceptionSeconds }));
    }
}

internal sealed class ListMyIntradayOffersTool : ContactCenterWorkforceToolBase
{
    public const string ToolName = "listMyIntradayOffers";

    public override string Name => ToolName;

    public override string Description => "Lists voluntary overtime and time off offers you can take.";

    protected override Permission Permission => WorkforcePermissions.UseWorkforcePortal;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {}, "required": [], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        var offers = await services.GetRequiredService<IntradayService>().OpenForAsync(worker, cancellationToken);
        var zone = await services.GetRequiredService<IWorkerTimeZoneService>().GetAsync(worker, null, cancellationToken);

        return ToJson(offers.Select(offer => new { id = offer.ItemId, kind = offer.Kind.ToString(), start = InZone(offer.StartUtc, zone), end = InZone(offer.EndUtc, zone), timeZone = zone, offer.Places }));
    }
}

internal sealed class TakeIntradayOfferTool : ContactCenterWorkforceToolBase
{
    public const string ToolName = "takeIntradayOffer";

    public override string Name => ToolName;

    public override string Description => "Takes a voluntary overtime or time off offer for the signed-in worker.";

    protected override Permission Permission => WorkforcePermissions.UseWorkforcePortal;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"id": {"type": "string"}}, "required": ["id"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        var service = services.GetRequiredService<IntradayService>();
        if (Read(arguments, "id") is not { } id || !(await service.OpenForAsync(worker, cancellationToken)).Any(item => item.ItemId == id))
        {
            return "Offer unavailable.";
        }

        var errors = await service.TakeAsync(id, worker.ItemId, user.Identity.Name, cancellationToken);
        if (errors.Count > 0)
        {
            return string.Join(" ", errors);
        }

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        return "Offer accepted.";
    }
}
