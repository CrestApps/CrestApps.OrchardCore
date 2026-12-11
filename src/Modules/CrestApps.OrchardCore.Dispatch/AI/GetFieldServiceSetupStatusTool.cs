using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Dispatch.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Dispatch.AI;

/// <summary>
/// Gives the field service Get Started checklist, as its page shows it, from <see cref="FieldServiceSetupChecklist"/>:
/// each setup step in order, what is there now, whether it is done, and the page to open for it.
/// </summary>
internal sealed class GetFieldServiceSetupStatusTool : DispatchAdminToolBase
{
    public const string ToolName = "getFieldServiceSetupStatus";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Gives the field service Get Started checklist: each setup step in order (maps, territories, technicians, shifts, work order types, assets, customer notices, the Field page, the first visits), what is there now, whether it is done, and the page to open for it. A step whose feature is off says so.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DispatchPermissions.ManageDispatchSettings;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var links = services.GetService<LinkGenerator>();
        Func<string, string, object, string> actionUrl = httpContext is null || links is null
            ? null
            : (action, controller, values) => links.GetPathByAction(httpContext, action, controller, values);
        Func<string, string> contentUrl = httpContext is null
            ? null
            : path => httpContext.Request.PathBase.Add(new PathString(path.TrimStart('~'))).Value;

        var model = await services.GetRequiredService<FieldServiceSetupChecklist>().BuildAsync(actionUrl, contentUrl, cancellationToken);
        var steps = model.Steps.Select((step, index) => new
        {
            step = index + 1,
            title = step.Title,
            description = step.Description,
            status = step.Status,
            done = step.Done,
            featureOff = step.FeatureOff,
            page = step.Action,
            path = step.Url,
        }).ToList();

        return DispatchAdminTools.Json(new
        {
            done = steps.Count(step => step.done),
            total = steps.Count,
            next = steps.FirstOrDefault(step => !step.done && step.status is not null)?.title,
            steps,
        });
    }
}
