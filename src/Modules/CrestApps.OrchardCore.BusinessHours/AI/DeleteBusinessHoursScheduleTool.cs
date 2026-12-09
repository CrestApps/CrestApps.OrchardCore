using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.BusinessHours.AI;

internal sealed class DeleteBusinessHoursScheduleTool : BusinessHoursToolBase
{
    public const string TheName = "deleteBusinessHoursSchedule";

    public override string Name => TheName;

    public override string Description => "Deletes an unused business hours schedule by id.";

    protected override Permission Permission => BusinessHoursPermissions.ManageBusinessHoursSchedules;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"id":{"type":"string"}},"required":["id"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<INamedCatalogManager<BusinessHoursSchedule>>();
        if (!arguments.TryGetFirstString("id", out var id) || string.IsNullOrWhiteSpace(id) ||
            await manager.FindByIdAsync(id, cancellationToken) is not { } schedule)
        {
            return "Schedule unavailable.";
        }

        var uses = await services.GetServices<IBusinessHoursScheduleUsageProvider>().GetUsagesAsync(id, cancellationToken);
        if (uses.Count > 0)
        {
            return "The schedule is still in use.";
        }

        return await manager.DeleteAsync(schedule, cancellationToken) ? "Schedule deleted." : "The schedule could not be deleted.";
    }
}
