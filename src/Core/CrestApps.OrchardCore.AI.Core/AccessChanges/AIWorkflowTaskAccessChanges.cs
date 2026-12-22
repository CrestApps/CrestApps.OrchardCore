using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// Records the role a workflow's AI task runs its tools as, whichever way it is saved: the workflow designer or the AI's
/// own workflow tools.
/// </summary>
public static class AIWorkflowTaskAccessChanges
{
    /// <summary>
    /// The type of record, as recorded.
    /// </summary>
    public const string ResourceType = "WorkflowTask";

    /// <summary>
    /// The name of the role the task runs its tools as.
    /// </summary>
    public const string ToolRole = "tool role";

    /// <summary>
    /// Records the roles the AI tasks of a new workflow run their tools as.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="workflowType">The workflow, once saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task RecordNewWorkflowAsync(IServiceProvider services, WorkflowType workflowType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(workflowType);

        if (services.GetService<AIToolAccessChangeRecorder>() is not { } recorder)
        {
            return;
        }

        foreach (var activity in workflowType.Activities ?? [])
        {
            if (activity?.Properties?[AIServiceIdentityWorkflows.RoleNameProperty] is JsonValue value &&
                value.TryGetValue<string>(out var roleName) &&
                !string.IsNullOrWhiteSpace(roleName))
            {
                await recorder.ChangedAsync(
                    ResourceType,
                    GetId(workflowType.WorkflowTypeId, activity.ActivityId, activity.Name),
                    GetName(workflowType.Name, activity.Name),
                    before: null,
                    GetAccessSettings(roleName.Trim()),
                    cancellationToken);
            }
        }
    }

    /// <summary>
    /// Records a change of the role an AI task runs its tools as, made in the workflow designer, once the action has run
    /// and if the form is still valid.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor, whose request names the workflow and the task.</param>
    /// <param name="activityName">The name of the task's type.</param>
    /// <param name="savedRoleName">The role before the change.</param>
    /// <param name="roleName">The role after the change.</param>
    /// <param name="modelState">The form's model state.</param>
    /// <returns>A task.</returns>
    public static async Task RecordEditAsync(IHttpContextAccessor httpContextAccessor, string activityName, string savedRoleName, string roleName, ModelStateDictionary modelState)
    {
        if (string.Equals(savedRoleName, roleName, StringComparison.Ordinal))
        {
            return;
        }

        var httpContext = httpContextAccessor?.HttpContext;
        var workflowType = await FindWorkflowTypeAsync(httpContext);

        await AIToolAccessSettingsChanges.RecordAsync(
            httpContextAccessor,
            ResourceType,
            GetId(workflowType?.WorkflowTypeId, ReadRequestValue(httpContext, "activityId"), activityName),
            GetName(workflowType?.Name, activityName),
            GetAccessSettings(savedRoleName),
            GetAccessSettings(roleName),
            modelState);
    }

    // An activity does not know its own ID or its workflow; the designer's address names both.
    private static async Task<WorkflowType> FindWorkflowTypeAsync(HttpContext httpContext)
        => long.TryParse(ReadRequestValue(httpContext, "workflowTypeId"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
            httpContext.RequestServices?.GetService<IWorkflowTypeStore>() is { } store
            ? await store.GetAsync(id)
            : null;

    private static string ReadRequestValue(HttpContext httpContext, string name)
    {
        if (httpContext is null)
        {
            return null;
        }

        return httpContext.Request.RouteValues.TryGetValue(name, out var value) && value is not null
            ? Convert.ToString(value, CultureInfo.InvariantCulture)
            : httpContext.Request.Query[name].ToString();
    }

    private static IReadOnlyDictionary<string, AIToolAccessSnapshot> GetAccessSettings(string roleName)
        => AIToolAccessSettingsChanges.Build((ToolRole, AIToolAccessSnapshots.ForValue(roleName)));

    private static string GetId(string workflowTypeId, string activityId, string activityName)
        => string.IsNullOrEmpty(workflowTypeId) || string.IsNullOrEmpty(activityId)
            ? activityName
            : $"{workflowTypeId}/{activityId}";

    private static string GetName(string workflowName, string activityName)
        => string.IsNullOrEmpty(workflowName)
            ? activityName
            : $"{workflowName}: {activityName}";
}
