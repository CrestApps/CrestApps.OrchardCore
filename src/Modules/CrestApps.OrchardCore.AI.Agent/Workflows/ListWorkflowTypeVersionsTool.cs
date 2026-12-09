using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Agent.Workflows;

/// <summary>
/// Lists the published versions of a workflow, the most recent first, from the workflow type version store, as the
/// Versions panel of the designer does. The panel's draft state, instance counts and comparison need services of the
/// Workflows module and are not offered.
/// </summary>
public sealed class ListWorkflowTypeVersionsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listWorkflowTypeVersions";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "workflowTypeId": {
          "type": "string",
          "description": "The workflow type ID, numeric ID or exact name of the workflow, from listWorkflowTypes."
        },
        "compareVersionId": {
          "type": "string",
          "description": "A versionId to compare: returns the activities and transitions added, removed or changed between it and withVersionId (or the workflow as it runs now)."
        },
        "withVersionId": {
          "type": "string",
          "description": "With compareVersionId, the other version. Leave it out to compare with the workflow as it runs now."
        },
        "page": {
          "type": "integer",
          "minimum": 1,
          "description": "The page to return, starting at 1."
        },
        "pageSize": {
          "type": "integer",
          "minimum": 1,
          "maximum": 50,
          "description": "The number of versions per page, 20 by default and 50 at most."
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
    public override string Description => "Lists a workflow's published versions, the most recent first: number, name, who published it, when, and its activity and transition counts, with the version that runs now marked. With compareVersionId it lists what changed between two versions, or a version and the workflow as it runs now.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, WorkflowsPermissions.ManageWorkflows))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var reference = arguments.GetFirstValueOrDefault<string>("workflowTypeId");
        var workflowType = await WorkflowToolSupport.FindWorkflowTypeAsync(services.GetRequiredService<IWorkflowTypeStore>(), reference);

        if (workflowType is null)
        {
            return $"There is no workflow '{reference}'. Call listWorkflowTypes to find its ID.";
        }

        var (page, pageSize) = AgentToolResults.ReadPaging(arguments);
        var localClock = services.GetRequiredService<ILocalClock>();
        var versions = (await services.GetRequiredService<IWorkflowTypeVersionStore>().ListAsync(workflowType.WorkflowTypeId)).ToList();

        if (arguments.TryGetFirstString("compareVersionId", out var compareVersionId) && !string.IsNullOrWhiteSpace(compareVersionId))
        {
            arguments.TryGetFirstString("withVersionId", out var withVersionId);

            var left = versions.FirstOrDefault(version => string.Equals(version.VersionId, compareVersionId.Trim(), StringComparison.Ordinal));
            var right = string.IsNullOrWhiteSpace(withVersionId)
                ? null
                : versions.FirstOrDefault(version => string.Equals(version.VersionId, withVersionId.Trim(), StringComparison.Ordinal));

            if (left is null || (!string.IsNullOrWhiteSpace(withVersionId) && right is null))
            {
                return $"Nothing was compared: the workflow '{workflowType.Name}' has no version '{(left is null ? compareVersionId : withVersionId)}'. Call listWorkflowTypeVersions without compareVersionId to see the versions.";
            }

            return AgentToolResults.Json(new
            {
                workflowTypeId = workflowType.WorkflowTypeId,
                name = workflowType.Name,
                from = new { versionId = left.VersionId, version = left.Version },
                to = right is null ? (object)new { current = true } : new { versionId = right.VersionId, version = right.Version },
                changes = WorkflowVersionComparison.Compare(
                    left.Activities.Select(activity => (activity.ActivityId, activity.Name, JsonSerializer.Serialize(activity.Properties))),
                    left.Transitions.Select(transition => $"{transition.SourceActivityId}:{transition.SourceOutcomeName}->{transition.DestinationActivityId}"),
                    (right is null ? workflowType.Activities : right.Activities).Select(activity => (activity.ActivityId, activity.Name, JsonSerializer.Serialize(activity.Properties))),
                    (right is null ? workflowType.Transitions : right.Transitions).Select(transition => $"{transition.SourceActivityId}:{transition.SourceOutcomeName}->{transition.DestinationActivityId}")),
            });
        }
        var items = new List<object>();

        foreach (var version in versions.Skip((page - 1) * pageSize).Take(pageSize))
        {
            items.Add(new
            {
                versionId = version.VersionId,
                version = version.Version,
                name = version.Name,
                isPublished = version.VersionId == workflowType.VersionId,
                createdAt = await AgentToolResults.ToLocalAsync(localClock, version.CreatedUtc),
                createdBy = version.CreatedByUserName,
                activities = version.Activities.Count,
                transitions = version.Transitions.Count,
                variables = version.Variables.Count,
            });
        }

        return AgentToolResults.Json(new
        {
            workflowTypeId = workflowType.WorkflowTypeId,
            name = workflowType.Name,
            items,
            total = versions.Count,
            page,
            pageSize,
            truncated = versions.Count > page * pageSize,
            timeZone = await AgentToolResults.GetTimeZoneIdAsync(localClock),
            note = "Unpublished designer changes and the differences between versions are shown in the designer, not by this tool.",
            designerUrl = WorkflowToolSupport.GetDesignerPath(services, workflowType),
        });
    }
}

/// <summary>
/// Lists what changed between two workflow definitions: activities added, removed or changed (by id), and transitions
/// added or removed.
/// </summary>
internal static class WorkflowVersionComparison
{
    public static object Compare(
        IEnumerable<(string Id, string Name, string Properties)> fromActivities,
        IEnumerable<string> fromTransitions,
        IEnumerable<(string Id, string Name, string Properties)> toActivities,
        IEnumerable<string> toTransitions)
    {
        var before = fromActivities.ToDictionary(activity => activity.Id, StringComparer.Ordinal);
        var after = toActivities.ToDictionary(activity => activity.Id, StringComparer.Ordinal);
        var transitionsBefore = fromTransitions.ToHashSet(StringComparer.Ordinal);
        var transitionsAfter = toTransitions.ToHashSet(StringComparer.Ordinal);

        return new
        {
            activitiesAdded = after.Keys.Except(before.Keys).Select(id => new { id, activity = after[id].Name }).ToList(),
            activitiesRemoved = before.Keys.Except(after.Keys).Select(id => new { id, activity = before[id].Name }).ToList(),
            activitiesChanged = before.Keys.Intersect(after.Keys)
                .Where(id => !string.Equals(before[id].Properties, after[id].Properties, StringComparison.Ordinal) || !string.Equals(before[id].Name, after[id].Name, StringComparison.Ordinal))
                .Select(id => new { id, activity = after[id].Name })
                .ToList(),
            transitionsAdded = transitionsAfter.Except(transitionsBefore).ToList(),
            transitionsRemoved = transitionsBefore.Except(transitionsAfter).ToList(),
        };
    }
}
