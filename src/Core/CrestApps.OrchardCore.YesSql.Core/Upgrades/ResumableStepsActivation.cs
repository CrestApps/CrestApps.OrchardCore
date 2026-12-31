using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// Starts a resumable step as part of the tenant's activation.
/// </summary>
public static class ResumableStepsActivation
{
    /// <summary>
    /// Asks for a step from a migration, and runs its first batch when the migrations are done. Orchard Core holds back the
    /// tenant's requests and background tasks until then, so where one batch is enough nothing ever works with records the
    /// step has not reached. The background task runs what is left, which is everything when the first batch fails or the
    /// site stops during it.
    /// </summary>
    /// <param name="steps">The resumable steps.</param>
    /// <param name="name">The step's name.</param>
    /// <param name="data">Data for the step, by key, or <see langword="null"/>.</param>
    /// <returns>A task.</returns>
    /// <remarks>
    /// Requests give up waiting for the activation after 30 seconds, so a step's batch must be short
    /// (<see cref="Migrations.CatalogIndexBackfill.RunBatchAsync"/> stops after a few seconds).
    /// </remarks>
    public static async Task RequestAtActivationAsync(this ResumableSteps steps, string name, IReadOnlyDictionary<string, string> data = null)
    {
        ArgumentNullException.ThrowIfNull(steps);

        await steps.RequestAsync(name, data);

        ShellScope.AddDeferredTask(scope => RunFirstBatchAsync(scope.ServiceProvider, name));
    }

    private static async Task RunFirstBatchAsync(IServiceProvider services, string name)
    {
        var logger = services.GetRequiredService<ILogger<ResumableSteps>>();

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
    }
}
