using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// Starts a resumable step as part of the tenant's activation.
/// </summary>
public static class ResumableStepsActivation
{
    // The first batches of one activation run one after another. Once they took this long together, the background task runs
    // the steps that are left from their start, except the ones that always run: requests still get their answer in time.
    private static readonly TimeSpan _maxTotalTime = TimeSpan.FromSeconds(10);

    // The key, in the scope the migrations run in, of the time the first batches took so far.
    private static readonly object _totalTimeKey = new();

    /// <summary>
    /// Asks for a step from a migration, and runs its first batch when the migrations are done. Orchard Core holds back the
    /// tenant's requests and background tasks until then, so where one batch is enough nothing ever works with records the
    /// step has not reached. The background task runs what is left, which is everything when the first batch fails, the site
    /// stops during it, or the first batches before it took ten seconds together.
    /// </summary>
    /// <param name="steps">The resumable steps.</param>
    /// <param name="name">The step's name.</param>
    /// <param name="data">Data for the step, by key, or <see langword="null"/>.</param>
    /// <param name="always">Whether the first batch runs however long the ones before it took: for the rare step whose work the
    /// site can't do without for a minute, because nothing that reads its records knows that the step is pending.</param>
    /// <returns>A task.</returns>
    /// <remarks>
    /// Requests give up waiting for the activation after 30 seconds, so a batch must stop after a few seconds
    /// (<see cref="Migrations.CatalogIndexBackfill.RunBatchAsync"/> does).
    /// </remarks>
    public static Task RequestAtActivationAsync(this ResumableSteps steps, string name, IReadOnlyDictionary<string, string> data = null, bool always = false)
        => steps.RequestAtActivationAsync(name, data, always ? TimeSpan.MaxValue : _maxTotalTime);

    /// <summary>
    /// Asks for a step as the other overload does, with a time of its own for the first batches together.
    /// </summary>
    /// <param name="steps">The resumable steps.</param>
    /// <param name="name">The step's name.</param>
    /// <param name="data">Data for the step, by key, or <see langword="null"/>.</param>
    /// <param name="maxTotalTime">How long the first batches before this one may take for it to run in the activation.</param>
    /// <returns>A task.</returns>
    internal static async Task RequestAtActivationAsync(this ResumableSteps steps, string name, IReadOnlyDictionary<string, string> data, TimeSpan maxTotalTime)
    {
        ArgumentNullException.ThrowIfNull(steps);

        await steps.RequestAsync(name, data);

        // Each deferred task has a scope of its own, so what they share is taken from the one that asks for them.
        var totalTime = ShellScope.GetOrCreate(_totalTimeKey, () => new Stopwatch());

        ShellScope.AddDeferredTask(scope => RunFirstBatchAsync(scope.ServiceProvider, name, totalTime, maxTotalTime));
    }

    private static async Task RunFirstBatchAsync(IServiceProvider services, string name, Stopwatch totalTime, TimeSpan maxTotalTime)
    {
        var logger = services.GetRequiredService<ILogger<ResumableSteps>>();

        if (totalTime.Elapsed > maxTotalTime)
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("The background task runs the resumable step '{Step}' from its start: the steps before it took {Seconds} seconds of the activation.", name, (int)totalTime.Elapsed.TotalSeconds);
            }

            return;
        }

        totalTime.Start();

        try
        {
            // In a scope of its own, which saves the step's work and its progress together as it closes: a save that fails
            // is caught here and doesn't fail the activation. A scope that activates the tenant would wait for this one.
            await ShellScope.UsingChildScopeAsync(
                scope => scope.ServiceProvider.GetRequiredService<ResumableSteps>().RunPendingAsync(
                    scope.ServiceProvider.GetServices<IResumableStep>().Where(step => string.Equals(step.Name, name, StringComparison.Ordinal)),
                    logger),
                activateShell: false);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The first batch of the resumable step '{Step}' failed; the background task runs it again.", name);
        }
        finally
        {
            totalTime.Stop();
        }
    }
}
