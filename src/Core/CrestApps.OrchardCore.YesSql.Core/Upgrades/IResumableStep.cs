namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// Work an upgrade or a change asks for that is too large for the request or the tenant's activation that started it,
/// such as giving every open record a timer or moving every record's notes. A migration or a handler asks for a step by
/// name (<see cref="ResumableSteps.RequestAsync"/>); a job runs one batch of each pending step every minute,
/// keeping its cursor, until the step says it is done. A run that stops part way, or a step that throws, is simply run
/// again, so a step must be safe to repeat.
/// </summary>
public interface IResumableStep
{
    /// <summary>
    /// Gets the step's name, such as <c>WorkOrders.ServiceLevelTimers</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Runs one batch of the step.
    /// </summary>
    /// <param name="context">The step's cursor and data, kept between runs.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when the step is done.</returns>
    Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default);
}
