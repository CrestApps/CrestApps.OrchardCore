using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Workforce.AI;

internal sealed class GetWorkforceSetupStatusTool : WorkforceAIToolBase
{
    public const string ToolName = "getWorkforceSetupStatus";

    public override string Name => ToolName;

    public override string Description => "Reads the Workforce Get Started checklist, including disabled features, counts and next steps.";

    public override JsonElement JsonSchema { get; } = Schema("""{"type":"object","properties":{},"additionalProperties":false}""");

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, WorkforcePermissions.ManageTeams))
        {
            return "You may not view workforce setup.";
        }

        var model = await services.GetRequiredService<WorkforceSetupChecklist>().BuildAsync(null, cancellationToken);
        return JsonSerializer.Serialize(model.Steps.Select(step => new
        {
            step.Title,
            step.Description,
            step.Status,
            step.Done,
            step.FeatureOff,
            step.Action,
        }), JsonOptions);
    }
}
