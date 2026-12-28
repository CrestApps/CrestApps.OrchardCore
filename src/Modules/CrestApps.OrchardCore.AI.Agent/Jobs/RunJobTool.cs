using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;

namespace CrestApps.OrchardCore.AI.Agent.Jobs;

/// <summary>
/// Queues a run of a job without parameters, as <b>Run now</b> on the Jobs page does. The run executes later, on one
/// server; the tool only reports that it was queued.
/// </summary>
public sealed class RunJobTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "runJob";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": {
          "type": "string",
          "description": "The technical name of the job to run, from listJobs."
        }
      },
      "required": [
        "name"
      ],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Queues a run of one of the site's jobs now, outside its schedule. It returns once the run is queued, with its run ID; use listJobs with that ID afterwards to see the result.";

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

        if (!arguments.TryGetFirstString("name", out var name))
        {
            return "Nothing was run: give the technical name of the job, from listJobs.";
        }

        var job = arguments.GetAuthorizedRecord<JobDescriptor>() ?? JobToolSupport.GetOptions(services).Find(name.Trim());

        if (job is null)
        {
            return $"Nothing was run: there is no job named '{name}'. Call listJobs to see the technical names.";
        }

        if (!job.CanRunManually)
        {
            return $"Nothing was run: the job '{job.Name}' can't be started by hand. The feature it belongs to starts it when there is work for it.";
        }

        var jobManager = services.GetRequiredService<IJobManager>();
        var active = await jobManager.FindActiveAsync(job.Name, JobToolSupport.DeduplicationKey);

        var run = active ?? await jobManager.EnqueueAsync(job.Name, configure: request =>
        {
            request.Trigger = JobTriggers.Manual;
            request.TriggeredBy = AIToolCallerPrincipal.Get(services)?.Identity?.Name;
            request.DeduplicationKey = JobToolSupport.DeduplicationKey;
        });

        return AgentToolResults.Json(new
        {
            name = job.Name,
            title = JobToolSupport.GetTitle(services, job),
            runId = run.RunId,
            result = active is null ? "Queued" : "AlreadyActive",
            status = run.Status.ToString(),
            message = active is null
                ? "The run was queued. It starts once this reply is complete."
                : "A run started from the chat has not ended yet; no other run was queued.",
            link = AgentToolLinks.GetAdminPath(services, OrchardCoreFeatureIds.Jobs, "JobRun", "Details", new() { ["runId"] = run.RunId }),
            note = "The run has not finished yet. Call listJobs with this runId later to see whether it succeeded.",
        });
    }
}
