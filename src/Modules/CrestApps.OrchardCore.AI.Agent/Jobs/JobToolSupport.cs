using System.Security.Claims;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Jobs;

/// <summary>
/// What the job tools share: the registered jobs, who may manage one, and how a run is described.
/// </summary>
internal static class JobToolSupport
{
    /// <summary>
    /// The deduplication key of the runs the assistant starts. It keeps a repeated call from queuing the same work twice,
    /// and lets the list find the last run the assistant started.
    /// </summary>
    public const string DeduplicationKey = "CrestApps.AI.Agent:RunJob";

    /// <summary>
    /// The number of log messages a run is described with, the newest ones.
    /// </summary>
    public const int MaxLogEntries = 20;

    /// <summary>
    /// Gets the registered jobs.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The jobs.</returns>
    public static JobOptions GetOptions(IServiceProvider services)
        => services.GetRequiredService<IOptions<JobOptions>>().Value;

    /// <summary>
    /// Gets the title of a job, or its name when it has no title, as the Jobs page does.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="job">The job.</param>
    /// <returns>The title.</returns>
    public static string GetTitle(IServiceProvider services, JobDescriptor job)
        => Localize(services, job.Title) ?? job.Name;

    /// <summary>
    /// Gets what a job does.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="job">The job.</param>
    /// <returns>The description, or <see langword="null"/> when it has none.</returns>
    public static string GetDescription(IServiceProvider services, JobDescriptor job)
        => Localize(services, job.Description);

    /// <summary>
    /// Determines whether the caller of a tool may run a job and read what its runs recorded.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="job">The job, or <see langword="null"/> when it is not registered anymore.</param>
    /// <returns><see langword="true"/> when the caller may.</returns>
    public static Task<bool> CanManageAsync(IServiceProvider services, JobDescriptor job)
        => CanManageAsync(
            services.GetRequiredService<IAuthorizationService>(),
            AIToolCallerPrincipal.Get(services) ?? new ClaimsPrincipal(new ClaimsIdentity()),
            job);

    /// <summary>
    /// Determines whether a user may run a job and read what its runs recorded, as the Jobs pages do: with the permission
    /// to manage the jobs, and the one the job asks for besides it.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="user">The user.</param>
    /// <param name="job">The job, or <see langword="null"/> when it is not registered anymore.</param>
    /// <returns><see langword="true"/> when the user may.</returns>
    public static async Task<bool> CanManageAsync(IAuthorizationService authorizationService, ClaimsPrincipal user, JobDescriptor job)
        => await authorizationService.AuthorizeAsync(user, OrchardCorePermissions.ManageJobs) &&
            (job?.Permission is null || await authorizationService.AuthorizeAsync(user, job.Permission));

    /// <summary>
    /// Describes a run for a tool result, in the user's or the site's time zone. The stack trace of a failure is left out;
    /// the error message is enough to explain it.
    /// </summary>
    /// <param name="localClock">The local clock.</param>
    /// <param name="run">The run.</param>
    /// <param name="withOutput">Whether to add the result and the log, which only those who may manage the job can read.</param>
    /// <returns>The run, or <see langword="null"/> when there is none.</returns>
    public static async Task<object> DescribeRunAsync(ILocalClock localClock, JobRun run, bool withOutput)
    {
        if (run is null)
        {
            return null;
        }

        List<object> log = null;

        if (withOutput && run.Log.Count > 0)
        {
            log = [];

            foreach (var entry in run.Log.TakeLast(MaxLogEntries))
            {
                log.Add(new
                {
                    time = await AgentToolResults.ToLocalAsync(localClock, entry.Utc),
                    level = entry.Level.ToString(),
                    message = entry.Message,
                });
            }
        }

        var duration = run.GetDuration();

        return new
        {
            runId = run.RunId,
            title = run.Title,
            status = run.Status.ToString(),
            trigger = run.Trigger,
            triggeredBy = run.TriggeredBy,
            queuedTime = await AgentToolResults.ToLocalAsync(localClock, run.CreatedUtc),
            startTime = await AgentToolResults.ToLocalAsync(localClock, run.StartedUtc),
            endTime = await AgentToolResults.ToLocalAsync(localClock, run.CompletedUtc),
            durationSeconds = duration is null ? (double?)null : Math.Round(duration.Value.TotalSeconds, 3),
            progress = run.IsCompleted ? null : run.Progress,
            progressMessage = run.IsCompleted ? null : run.ProgressMessage,
            errorMessage = string.IsNullOrEmpty(run.Error) ? null : run.Error,
            result = withOutput ? run.Result : null,
            log,
        };
    }

    private static string Localize(IServiceProvider services, LocalizationSource source)
        => source is null
            ? null
            : services.GetRequiredService<IStringLocalizerFactory>().Localize(source)?.Value;
}
