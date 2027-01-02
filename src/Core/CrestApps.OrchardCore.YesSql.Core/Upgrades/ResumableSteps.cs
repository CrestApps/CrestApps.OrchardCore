using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Documents;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Jobs;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// Asks for resumable steps and keeps their progress.
/// </summary>
public sealed class ResumableSteps
{
    private readonly IDocumentManager<ResumableStepsDocument> _documents;
    private readonly IJobScheduleManager _schedules;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResumableSteps"/> class.
    /// </summary>
    /// <param name="documents">The document that keeps the pending steps.</param>
    /// <param name="schedules">The schedules of the jobs, or <see langword="null"/> to leave the job's schedule alone.</param>
    public ResumableSteps(IDocumentManager<ResumableStepsDocument> documents, IJobScheduleManager schedules = null)
    {
        _documents = documents;
        _schedules = schedules;
    }

    /// <summary>
    /// Asks for a step. Asking again for a pending step keeps its cursor and adds the data.
    /// </summary>
    /// <param name="name">The step's name.</param>
    /// <param name="data">Data for the step, by key, or <see langword="null"/>.</param>
    /// <returns>A task.</returns>
    public async Task RequestAsync(string name, IReadOnlyDictionary<string, string> data = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        var document = await _documents.GetOrCreateMutableAsync();

        if (!document.Pending.TryGetValue(name, out var context))
        {
            document.Pending[name] = context = new ResumableStepContext();
        }

        foreach (var (key, value) in data ?? new Dictionary<string, string>())
        {
            context.Data[key] = value;
        }

        // Saved together with the step, so a step is never pending while the job is paused.
        if (document.IsJobPaused && _schedules is not null)
        {
            document.IsJobPaused = false;
            await _schedules.SetEnabledAsync(ResumableStepsJob.Name, enabled: true);
        }

        await _documents.UpdateAsync(document);
    }

    /// <summary>
    /// Turns the schedule of the job off when no step is pending, until the next request: each run is stored, and most
    /// tenants have nothing to run after an upgrade.
    /// </summary>
    /// <returns><see langword="true"/> when no step is pending, so the job's schedule is off.</returns>
    public async Task<bool> PauseWhenIdleAsync()
    {
        if (_schedules is null || (await _documents.GetOrCreateImmutableAsync()).Pending.Count > 0)
        {
            return false;
        }

        var document = await _documents.GetOrCreateMutableAsync();

        if (document.Pending.Count > 0)
        {
            return false;
        }

        // The document is saved even when it was paused already, so a request made meanwhile fails this run rather than
        // being left with a job that doesn't run.
        if (await _schedules.SetEnabledAsync(ResumableStepsJob.Name, enabled: false))
        {
            // Only a schedule turned off here is turned on again. One that was off already is somebody's choice.
            document.IsJobPaused = true;
        }

        await _documents.UpdateAsync(document);

        return true;
    }

    /// <summary>
    /// Returns whether a step is pending.
    /// </summary>
    /// <param name="name">The step's name.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public async Task<bool> IsPendingAsync(string name)
        => (await _documents.GetOrCreateImmutableAsync()).Pending.ContainsKey(name);

    /// <summary>
    /// Runs one batch of each pending step that has a registered <see cref="IResumableStep"/>, keeps the cursors, and
    /// drops the steps that are done.
    /// </summary>
    /// <param name="steps">The registered steps.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many steps ran.</returns>
    /// <remarks>
    /// The steps run in the caller's scope and share its session, which the caller saves. A step whose writes fail when
    /// that session is saved takes the other steps' writes with it; the job runs each step in a scope of its
    /// own instead (<see cref="RunPendingInScopesAsync"/>).
    /// </remarks>
    public Task<int> RunPendingAsync(IEnumerable<IResumableStep> steps, ILogger logger, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var byName = new Dictionary<string, IResumableStep>(StringComparer.Ordinal);

        foreach (var step in steps)
        {
            byName.TryAdd(step.Name, step);
        }

        return RunPendingAsync(byName.Keys, (name, context, token) => byName[name].RunAsync(context, token), logger, cancellationToken);
    }

    /// <summary>
    /// Runs one batch of each pending step, each in a child shell scope of its own whose session is saved right after the
    /// step, inside the step's own error handling (R8-Mi7): a step whose writes fail is the one logged, nothing of it is
    /// written (Orchard Core cancels a failed scope's session), and the other steps run and commit on sessions of their
    /// own, so one record that keeps failing never stops the other steps. Keeps the cursors of the steps that ran and
    /// drops the steps that are done.
    /// </summary>
    /// <param name="names">The names of the registered steps; each is resolved again in its own scope.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many steps ran.</returns>
    public Task<int> RunPendingInScopesAsync(IEnumerable<string> names, ILogger logger, CancellationToken cancellationToken = default)
        => RunPendingAsync(names, RunInChildScopeAsync, logger, cancellationToken);

    private static async Task<bool> RunInChildScopeAsync(string name, ResumableStepContext context, CancellationToken cancellationToken)
    {
        var done = false;

        await ShellScope.UsingChildScopeAsync(async scope =>
        {
            var services = scope.ServiceProvider;
            var step = services.GetServices<IResumableStep>().FirstOrDefault(step => string.Equals(step.Name, name, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"The resumable step '{name}' is not registered.");

            done = await step.RunAsync(context, cancellationToken);

            await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        });

        return done;
    }

    private async Task<int> RunPendingAsync(
        IEnumerable<string> names,
        Func<string, ResumableStepContext, CancellationToken, Task<bool>> run,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(logger);

        var pending = (await _documents.GetOrCreateImmutableAsync()).Pending;

        if (pending.Count == 0)
        {
            return 0;
        }

        var ran = 0;
        var done = new List<string>();
        var progress = new Dictionary<string, ResumableStepContext>(StringComparer.Ordinal);
        var seen = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        foreach (var name in names.Distinct(StringComparer.Ordinal).Where(pending.ContainsKey))
        {
            var context = new ResumableStepContext
            {
                Cursor = pending[name].Cursor,
                Data = new Dictionary<string, string>(pending[name].Data, StringComparer.Ordinal),
            };

            seen[name] = new Dictionary<string, string>(context.Data, StringComparer.Ordinal);

            try
            {
                if (await run(name, context, cancellationToken))
                {
                    done.Add(name);
                }

                progress[name] = context;
                ran++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The step runs again on the next pass, from the cursor it last kept.
                logger.LogError(exception, "The resumable step '{Step}' failed; it runs again on the next pass.", name);
            }
        }

        if (progress.Count > 0)
        {
            var document = await _documents.GetOrCreateMutableAsync();

            foreach (var (name, context) in progress)
            {
                if (!document.Pending.TryGetValue(name, out var kept))
                {
                    continue;
                }

                // A run that changed nothing, such as one that found another process at the same work, must not undo what
                // that process saved meanwhile.
                if (!done.Contains(name) && IsUnchanged(context, pending[name]))
                {
                    continue;
                }

                // Data asked for while the step ran is kept for the next run, even when the step said it was done.
                foreach (var key in kept.Data.Keys.Where(key => !seen[name].ContainsKey(key)))
                {
                    context.Data[key] = kept.Data[key];
                }

                // So is a value asked for meanwhile that the step left as it was. Asking for a step keeps its cursor, so a
                // cursor that moved is the progress of another run, whose data isn't mixed with this one's.
                if (string.Equals(kept.Cursor, pending[name].Cursor, StringComparison.Ordinal))
                {
                    foreach (var (key, value) in seen[name])
                    {
                        if (context.Data.TryGetValue(key, out var left) && left == value && kept.Data.TryGetValue(key, out var asked))
                        {
                            context.Data[key] = asked;
                        }
                    }
                }

                if (done.Contains(name) && context.Data.Count == seen[name].Keys.Count(context.Data.ContainsKey))
                {
                    document.Pending.Remove(name);

                    continue;
                }

                kept.Cursor = context.Cursor;
                kept.Data = context.Data;
            }

            await _documents.UpdateAsync(document);
        }

        return ran;
    }

    private static bool IsUnchanged(ResumableStepContext context, ResumableStepContext start)
        => string.Equals(context.Cursor, start.Cursor, StringComparison.Ordinal) &&
            context.Data.Count == start.Data.Count &&
            context.Data.All(entry => start.Data.TryGetValue(entry.Key, out var value) && string.Equals(entry.Value, value, StringComparison.Ordinal));
}
