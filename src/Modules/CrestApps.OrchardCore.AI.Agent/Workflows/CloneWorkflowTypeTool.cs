using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Workflows.Helpers;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Agent.Workflows;

/// <summary>
/// Copies a workflow under a new name, as the Clone action of the Workflows page does: a new workflow type ID, the
/// published activities, transitions, variables and execution settings, saved through the workflow type store. Unlike
/// the page, the copy is always disabled, so it does not react to the same events as the original.
/// </summary>
public sealed class CloneWorkflowTypeTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "cloneWorkflowType";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "workflowTypeId": {
          "type": "string",
          "description": "The workflow type ID, numeric ID or exact name of the workflow to copy, from listWorkflowTypes."
        },
        "name": {
          "type": "string",
          "description": "The name of the copy. Defaults to 'Copy-' followed by the name of the original."
        }
      },
      "required": [
        "workflowTypeId"
      ],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates a copy of a workflow under a new name, with its published activities, transitions, variables and settings. The copy is created disabled so it does not react to the same events as the original.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        var store = services.GetRequiredService<IWorkflowTypeStore>();
        var reference = arguments.GetFirstValueOrDefault<string>("workflowTypeId");
        var source = await WorkflowToolSupport.FindWorkflowTypeAsync(store, reference);

        if (source is null)
        {
            return $"Nothing was copied: there is no workflow '{reference}'. Call listWorkflowTypes to find its ID.";
        }

        var name = arguments.GetFirstValueOrDefault<string>("name")?.Trim();

        if (string.IsNullOrEmpty(name))
        {
            name = "Copy-" + source.Name;
        }

        var copy = new WorkflowType
        {
            Name = name,
            IsEnabled = false,
            Activities = source.Activities.Select(activity => activity.Clone()).ToList(),
            Transitions = source.Transitions.Select(transition => transition.Clone()).ToList(),
            Variables = source.Variables.Select(variable => variable.Clone()).ToList(),
        };

        source.CopyExecutionSettingsTo(copy);
        copy.WorkflowTypeId = services.GetRequiredService<IWorkflowTypeIdGenerator>().GenerateUniqueId(copy);

        // The URL of an HTTP Request event is signed for the original workflow, so the copy would start the original.
        var httpEvents = copy.Activities.Where(activity => activity.Name == WorkflowToolSupport.HttpRequestEventName).ToList();

        foreach (var activity in httpEvents)
        {
            activity.Properties.Remove("Url");
        }

        // The copy is a new workflow: its AI tasks keep their role only when the caller may choose it.
        var clearedRoles = new List<string>();
        var roles = services.GetService<AIServiceIdentityRoles>();

        if (roles is not null)
        {
            foreach (var (activity, roleName) in await AIServiceIdentityWorkflows.FindUnchoosableRolesAsync(roles, AIModuleTools.GetCaller(services), copy.Activities))
            {
                activity.Properties.Remove(AIServiceIdentityWorkflows.RoleNameProperty);
                clearedRoles.Add(roleName);
            }
        }

        await store.SaveAsync(copy);
        await AIWorkflowTaskAccessChanges.RecordNewWorkflowAsync(services, copy, cancellationToken);

        return AgentToolResults.Json(new
        {
            copied = true,
            source = new
            {
                workflowTypeId = source.WorkflowTypeId,
                name = source.Name,
            },
            id = copy.Id,
            workflowTypeId = copy.WorkflowTypeId,
            name = copy.Name,
            isEnabled = copy.IsEnabled,
            activities = copy.Activities.Count,
            designerUrl = WorkflowToolSupport.GetDesignerPath(services, copy),
            aiTasksNowRunAsVisitor = clearedRoles.Count == 0
                ? null
                : $"The AI tasks of the copy that ran as {string.Join(", ", clearedRoles.Distinct(StringComparer.OrdinalIgnoreCase).Select(role => $"'{role}'"))} now run their tools as a visitor: the user may not choose that role.",
            note = httpEvents.Count == 0
                ? "The copy is disabled. Turn it on with setWorkflowTypeEnabled when the user wants it to run."
                : "The copy is disabled. Its HTTP Request events have no URL yet: generate them in the designer before the copy is called.",
        });
    }
}
