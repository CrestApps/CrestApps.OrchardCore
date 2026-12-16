using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ServiceLevels.AI;

internal sealed class DeleteServiceLevelPolicyTool : ServiceLevelAIToolBase
{
    public const string TheName = "deleteServiceLevelPolicy";

    public override string Name => TheName;

    public override string Description => "Deletes a policy by id only when no records or running timers use it.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"id":{"type":"string"}},"required":["id"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, ServiceLevelsPermissions.ManageServiceLevelPolicies))
        {
            return "You may not manage service level policies.";
        }

        var manager = services.GetRequiredService<IServiceLevelPolicyManager>();
        if (ReadText(arguments, "id") is not { } id || await manager.FindByIdAsync(id, cancellationToken) is not { } policy)
        {
            return "Policy unavailable.";
        }

        foreach (var provider in services.GetServices<IServiceLevelPolicyUsageProvider>())
        {
            if ((await provider.GetUsagesAsync(policy, cancellationToken)).Count > 0)
            {
                return "The policy is still in use.";
            }
        }

        return await manager.DeleteAsync(policy, cancellationToken) ? "Policy deleted." : "The policy could not be deleted.";
    }
}

internal sealed class SaveServiceLevelPolicyTool : ServiceLevelAIToolBase
{
    public const string TheName = "saveServiceLevelPolicy";

    public override string Name => TheName;

    public override string Description => "Creates a named policy for a scope or edits by id. Omitted fields stay unchanged. Targets replace the grid. Use metric and priority keys; a new policy without a scope saves nothing and answers the scopes with their metric and priority keys. An empty schedule counts all hours.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{
          "id":{"type":"string"},"scope":{"type":"string"},"name":{"type":"string"},
          "description":{"type":"string"},"hoursScheduleId":{"type":"string"},"warningPercent":{"type":"integer"},
          "targets":{"type":"array","items":{"type":"object","properties":{
            "metric":{"type":"string"},"priority":{"type":"string"},"minutes":{"type":"integer","minimum":1}
          },"required":["metric","minutes"],"additionalProperties":false}}
        },"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, ServiceLevelsPermissions.ManageServiceLevelPolicies))
        {
            return "You may not manage service level policies.";
        }

        var manager = services.GetRequiredService<IServiceLevelPolicyManager>();
        var id = ReadText(arguments, "id");
        var existing = id is null ? null : await manager.FindByIdAsync(id, cancellationToken);
        if (arguments.ContainsKey("id") && existing is null)
        {
            return "Policy unavailable.";
        }

        var scopeName = ReadText(arguments, "scope") ?? existing?.Scope;
        if (existing is not null && !string.Equals(existing.Scope, scopeName, StringComparison.OrdinalIgnoreCase))
        {
            return $"Nothing was saved: an existing policy keeps its scope, {existing.Scope}.";
        }

        var scopes = services.GetServices<IServiceLevelScopeProvider>().ToArray();
        var scope = scopes.FirstOrDefault(item => string.Equals(item.Name, scopeName, StringComparison.OrdinalIgnoreCase));
        if (scope is null)
        {
            return existing is not null
                ? $"Nothing was saved: the feature the policy's scope, {existing.Scope}, belongs to is off."
                : scopes.Length == 0
                    ? "Nothing was saved: no feature that uses service levels, such as Tickets or Work Orders, is on."
                    : $"Nothing was saved: give the new policy one of these scopes. {string.Join(" ", await DescribeScopesAsync(scopes, cancellationToken))}";
        }

        var policy = existing is null ? await manager.NewAsync(cancellationToken: cancellationToken) : await manager.NewAsync(CatalogDeploymentSerializer.Export(existing), cancellationToken);
        if (existing is not null)
        {
            policy.ItemId = existing.ItemId;
        }

        policy.Scope = scope.Name;
        if (arguments.ContainsKey("name"))
        {
            policy.Name = ReadText(arguments, "name");
        }

        if (arguments.ContainsKey("description"))
        {
            policy.Description = ReadText(arguments, "description");
        }

        if (arguments.ContainsKey("hoursScheduleId"))
        {
            policy.HoursScheduleId = ReadText(arguments, "hoursScheduleId");
            if (policy.HoursScheduleId is not null && (services.GetService<IOpenHoursService>() is not { } hours ||
                !(await hours.ListSchedulesAsync(cancellationToken)).Any(schedule => schedule.Id == policy.HoursScheduleId)))
            {
                return "Choose an available business hours schedule.";
            }
        }

        if (arguments.ContainsKey("warningPercent"))
        {
            if (!arguments.TryGetFirst<int>("warningPercent", out var percent))
            {
                return "Supply a whole warning percentage.";
            }

            policy.WarningPercent = percent;
        }

        if (arguments.TryGetValue("targets", out var targets))
        {
            try
            {
                policy.Targets = JsonSerializer.SerializeToElement(targets).Deserialize<List<ServiceLevelTarget>>(JsonSerializerOptions.Web);
            }
            catch (JsonException)
            {
                return "Supply a list of metric, priority and minutes values.";
            }

            var metrics = await scope.GetMetricsAsync(cancellationToken);
            var priorities = await scope.GetPrioritiesAsync(cancellationToken);
            if (policy.Targets is null || policy.Targets.Any(target => target is null || target.Minutes <= 0 ||
                !metrics.Any(metric => metric.Key == target.Metric) ||
                !string.IsNullOrEmpty(target.Priority) && !priorities.Any(priority => priority.Key == target.Priority)) ||
                policy.Targets.GroupBy(target => (target.Metric, target.Priority ?? string.Empty)).Any(group => group.Count() > 1))
            {
                return $"Nothing was saved: use positive minutes and one target per metric and priority. {string.Join(" ", await DescribeScopesAsync([scope], cancellationToken))}";
            }
        }

        var validation = await manager.ValidateAsync(policy, cancellationToken);
        if (!validation.Succeeded)
        {
            return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
        }

        if (existing is null)
        {
            await manager.CreateAsync(policy, cancellationToken);
        }
        else
        {
            // The checked copy's settings go onto the stored policy: saving the copy itself would store a second one.
            var body = CatalogDeploymentSerializer.Export(policy);
            body.Remove(nameof(ServiceLevelPolicy.Properties));
            body.Remove(nameof(ServiceLevelPolicy.ItemId));

            await manager.UpdateAsync(existing, body, cancellationToken);
        }

        return Json(AIToolsStartup.DescribePolicy(existing ?? policy));
    }

    // The keys a policy of each scope takes, with the names people know them by.
    private static async Task<List<string>> DescribeScopesAsync(IEnumerable<IServiceLevelScopeProvider> scopes, CancellationToken cancellationToken)
    {
        var described = new List<string>();

        foreach (var scope in scopes)
        {
            var metrics = (await scope.GetMetricsAsync(cancellationToken)).Select(metric => $"{metric.Key} ({metric.Name})");
            var priorities = (await scope.GetPrioritiesAsync(cancellationToken)).Where(priority => !string.IsNullOrEmpty(priority.Key)).Select(priority => $"{priority.Key} ({priority.Name})").ToArray();

            described.Add($"{scope.Name}: metrics {string.Join(", ", metrics)}; {(priorities.Length == 0 ? "no priorities" : $"priorities {string.Join(", ", priorities)}, or leave priority out for all")}.");
        }

        return described;
    }
}
