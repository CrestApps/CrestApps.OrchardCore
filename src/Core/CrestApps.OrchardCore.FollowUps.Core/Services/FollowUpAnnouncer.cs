using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Tells the observers about a change that was saved to a follow-up. Each observer has a unit of work of its own, saved
/// after it: one that fails is logged, and neither sends the step again nor keeps the others from hearing of it.
/// </summary>
public sealed class FollowUpAnnouncer
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpAnnouncer"/> class.
    /// </summary>
    /// <param name="scopeFactory">Creates the unit of work of each observer.</param>
    /// <param name="logger">The logger.</param>
    public FollowUpAnnouncer(IServiceScopeFactory scopeFactory, ILogger<FollowUpAnnouncer> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Tells every observer about a change that is saved.
    /// </summary>
    /// <param name="kind">What happened.</param>
    /// <param name="followUp">The follow-up, as it was saved.</param>
    /// <param name="step">The step the change is about, if any.</param>
    /// <param name="actor">The id of the user who made the change, or <see langword="null"/> when code did.</param>
    /// <returns>A task.</returns>
    public async Task AnnounceAsync(FollowUpChangeKind kind, FollowUp followUp, FollowUpStep step = null, string actor = null)
    {
        for (var position = 0; ; position++)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            if (scope.ServiceProvider.GetServices<IFollowUpObserver>().ElementAtOrDefault(position) is not { } observer)
            {
                return;
            }

            try
            {
                await observer.OnChangedAsync(new FollowUpChange
                {
                    Kind = kind,
                    FollowUp = followUp,
                    Step = step,
                    Actor = actor,
                }, CancellationToken.None);

                await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "The observer {Observer} failed on the change {Change} of the follow-up {FollowUpId} ({Kind}).", observer.GetType().Name, kind, followUp.ItemId, followUp.Kind);
            }
        }
    }
}
