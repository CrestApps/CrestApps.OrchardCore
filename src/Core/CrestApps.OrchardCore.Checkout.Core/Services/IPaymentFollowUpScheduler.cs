namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Runs payment work that must not hold up the request that started it, such as canceling a blocked network's other
/// payments from a provider's webhook: each piece of work runs in a fresh tenant scope of its own, committed when it ends.
/// </summary>
public interface IPaymentFollowUpScheduler
{
    /// <summary>
    /// Schedules each piece of work to run, in its own fresh scope, once the current request has been answered, or once
    /// the current scope ends outside a request.
    /// </summary>
    /// <param name="work">The work, each given its scope's services.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task ScheduleAsync(IReadOnlyList<Func<IServiceProvider, Task>> work, CancellationToken cancellationToken = default);
}
