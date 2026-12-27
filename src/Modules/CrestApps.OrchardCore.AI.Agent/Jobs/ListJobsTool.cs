using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Jobs;

/// <summary>
/// Lists the jobs of the tenant as the Jobs page does: each registered job with its schedules and its last run. The runs
/// are read through <see cref="IJobManager"/>, which finds a run by its ID or its deduplication key only, so the last run is
/// the last one a schedule or the assistant started.
/// </summary>
public sealed class ListJobsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listJobs";

    private const string RunsNote = "lastRun is the last run a schedule or the assistant started; runs started from the Jobs page or by other code are listed under Tools > Jobs > Runs. lastRunDeleted means the last scheduled run is no longer stored: a job whose keepsSucceededRuns is false deletes each run that succeeds.";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": {
          "type": "string",
          "description": "The technical name of one job, from an earlier list. When given, only that job is returned, with the result and the log of its last run when the user may read them."
        },
        "runId": {
          "type": "string",
          "description": "The ID of one run, from runJob or an earlier list. When given, only that run is returned, with its result and log when the user may read them."
        },
        "search": {
          "type": "string",
          "description": "Text the job title, description or technical name must contain. Leave it out to list every job."
        },
        "status": {
          "type": "string",
          "enum": [
            "scheduled",
            "notScheduled",
            "running",
            "failed"
          ],
          "description": "Keeps only the jobs with a schedule that is on, the jobs without one, the jobs whose last run is queued or running, or the jobs whose last run failed. Leave it out to keep every job."
        },
        "page": {
          "type": "integer",
          "minimum": 1,
          "description": "The page to return, starting at 1. The default is 1."
        },
        "pageSize": {
          "type": "integer",
          "minimum": 1,
          "maximum": 50,
          "description": "The number of jobs on a page. The default is 20 and the most is 50."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the site's jobs, which do most of its background work, with their schedules, next start and last run; pass a job name or a run ID to also get the result and log of that run. Use it to answer why a job did not run or failed.";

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

        arguments.TryGetFirstString("name", out var name);
        arguments.TryGetFirstString("runId", out var runId);
        arguments.TryGetFirstString("search", out var search);
        arguments.TryGetFirstString("status", out var status);
        name = name?.Trim();
        runId = runId?.Trim();
        search = search?.Trim();
        status = status?.Trim();

        if (!string.IsNullOrEmpty(status) && status is not ("scheduled" or "notScheduled" or "running" or "failed"))
        {
            return $"The status '{status}' is not known. Use scheduled, notScheduled, running or failed, or leave it out.";
        }

        var options = JobToolSupport.GetOptions(services);
        var jobManager = services.GetRequiredService<IJobManager>();
        var localClock = services.GetRequiredService<ILocalClock>();

        if (!string.IsNullOrEmpty(runId))
        {
            return await DescribeRunAsync(services, options, jobManager, localClock, runId);
        }

        var schedules = (await services.GetRequiredService<IJobScheduleManager>().ListAsync())
            .ToLookup(schedule => schedule.JobName, StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrEmpty(name))
        {
            var job = options.Find(name);

            if (job is null)
            {
                return $"There is no job named '{name}'. Call listJobs without a name to see the technical names.";
            }

            var entry = new JobListing(job, JobToolSupport.GetTitle(services, job), JobToolSupport.GetDescription(services, job), [.. schedules[job.Name]]);

            return AgentToolResults.Json(new
            {
                job = await DescribeAsync(services, localClock, entry, await FindLastRunAsync(jobManager, entry), details: true),
                timeZone = await AgentToolResults.GetTimeZoneIdAsync(localClock),
                note = RunsNote,
            });
        }

        var entries = options.Jobs.Values
            .Select(job => new JobListing(job, JobToolSupport.GetTitle(services, job), JobToolSupport.GetDescription(services, job), [.. schedules[job.Name]]))
            .Where(entry => string.IsNullOrEmpty(search)
                || entry.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                || entry.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) == true
                || entry.Job.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Where(entry => status switch
            {
                "scheduled" => entry.Schedules.Any(schedule => schedule.IsEnabled),
                "notScheduled" => !entry.Schedules.Any(schedule => schedule.IsEnabled),
                _ => true,
            })
            .OrderBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var lastRuns = new Dictionary<string, LastRun>(StringComparer.OrdinalIgnoreCase);

        // Only these two need the last run of every job; otherwise the runs of the page are enough.
        if (status is "running" or "failed")
        {
            foreach (var entry in entries)
            {
                lastRuns[entry.Job.Name] = await FindLastRunAsync(jobManager, entry);
            }

            entries = entries
                .Where(entry => lastRuns[entry.Job.Name].Run is { } run && (status == "failed" ? run.Status == JobRunStatus.Failed : !run.IsCompleted))
                .ToList();
        }

        var (page, pageSize) = AgentToolResults.ReadPaging(arguments);
        var items = new List<object>();

        foreach (var entry in entries.Skip((page - 1) * pageSize).Take(pageSize))
        {
            var lastRun = lastRuns.TryGetValue(entry.Job.Name, out var found)
                ? found
                : await FindLastRunAsync(jobManager, entry);

            items.Add(await DescribeAsync(services, localClock, entry, lastRun, details: false));
        }

        return AgentToolResults.Json(new
        {
            items,
            total = entries.Count,
            page,
            pageSize,
            truncated = entries.Count > page * pageSize
                ? true
                : (bool?)null,
            timeZone = await AgentToolResults.GetTimeZoneIdAsync(localClock),
            note = RunsNote,
        });
    }

    private static async Task<string> DescribeRunAsync(IServiceProvider services, JobOptions options, IJobManager jobManager, ILocalClock localClock, string runId)
    {
        var run = await jobManager.GetAsync(runId);

        if (run is null)
        {
            return $"There is no run with the ID '{runId}'. A job that doesn't keep its succeeded runs deletes them as they complete, so a run that is gone usually succeeded.";
        }

        var job = options.Find(run.JobName);

        return AgentToolResults.Json(new
        {
            jobName = run.JobName,
            jobTitle = job is null ? run.JobName : JobToolSupport.GetTitle(services, job),
            run = await JobToolSupport.DescribeRunAsync(localClock, run, withOutput: await JobToolSupport.CanManageAsync(services, job)),
            timeZone = await AgentToolResults.GetTimeZoneIdAsync(localClock),
            link = AgentToolLinks.GetAdminPath(services, OrchardCoreFeatureIds.Jobs, "JobRun", "Details", new() { ["runId"] = run.RunId }),
        });
    }

    // A succeeded run may be deleted, so a schedule can know of a later run than the ones that are left. That run is then
    // the last one, or an older failure would look current.
    private static async Task<LastRun> FindLastRunAsync(IJobManager jobManager, JobListing entry)
    {
        var last = await jobManager.FindLastAsync(entry.Job.Name, JobToolSupport.DeduplicationKey);
        var lastUtc = last?.CreatedUtc ?? DateTime.MinValue;
        var isDeleted = false;

        foreach (var schedule in entry.Schedules.Where(schedule => !string.IsNullOrEmpty(schedule.LastRunId)))
        {
            var run = await jobManager.GetAsync(schedule.LastRunId);
            var runUtc = run?.CreatedUtc ?? schedule.LastOccurrenceUtc ?? DateTime.MinValue;

            if (runUtc >= lastUtc)
            {
                last = run;
                lastUtc = runUtc;
                isDeleted = run is null;
            }
        }

        return new LastRun(last, isDeleted);
    }

    private static async Task<object> DescribeAsync(IServiceProvider services, ILocalClock localClock, JobListing entry, LastRun lastRun, bool details)
    {
        var canManage = await JobToolSupport.CanManageAsync(services, entry.Job);
        var schedules = new List<object>();

        foreach (var schedule in entry.Schedules)
        {
            schedules.Add(new
            {
                name = schedule.Name,
                cron = schedule.Cron,
                timeZone = string.IsNullOrEmpty(schedule.TimeZoneId) ? schedule.NextOccurrenceTimeZoneId : schedule.TimeZoneId,
                enabled = schedule.IsEnabled,
                nextStartTime = schedule.IsEnabled ? await AgentToolResults.ToLocalAsync(localClock, schedule.NextOccurrenceUtc) : null,
                lastStartTime = await AgentToolResults.ToLocalAsync(localClock, schedule.LastOccurrenceUtc),
            });
        }

        return new
        {
            name = entry.Job.Name,
            title = entry.Title,
            description = entry.Description,
            canRun = canManage && entry.Job.CanRunManually,
            schedules,
            defaultSchedule = details ? entry.Job.Schedule : null,
            keepsSucceededRuns = entry.Job.KeepSucceededRuns,
            lastRun = await JobToolSupport.DescribeRunAsync(localClock, lastRun.Run, withOutput: details && canManage),
            lastRunDeleted = lastRun.IsDeleted ? true : (bool?)null,
            link = details
                ? AgentToolLinks.GetAdminPath(services, OrchardCoreFeatureIds.Jobs, "Job", "Index", new() { ["search"] = entry.Title })
                : null,
        };
    }

    private sealed record JobListing(JobDescriptor Job, string Title, string Description, IReadOnlyList<JobSchedule> Schedules);

    private readonly record struct LastRun(JobRun Run, bool IsDeleted);
}
