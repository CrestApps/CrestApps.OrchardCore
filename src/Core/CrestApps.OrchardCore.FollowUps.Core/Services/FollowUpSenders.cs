using CrestApps.OrchardCore.FollowUps.Services;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Tells whether something sends the steps of a kind of follow-up: its handler, or an observer such as the Workflows
/// feature's for a kind without one.
/// </summary>
public sealed class FollowUpSenders
{
    private readonly IEnumerable<IFollowUpObserver> _observers;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpSenders"/> class.
    /// </summary>
    /// <param name="observers">The observers of follow-up changes.</param>
    public FollowUpSenders(IEnumerable<IFollowUpObserver> observers)
    {
        _observers = observers;
    }

    /// <summary>
    /// Gets whether the steps of a kind can be sent. While they can't, they wait.
    /// </summary>
    /// <param name="kind">The kind, or <see langword="null"/> for one that no feature that is turned on registers.</param>
    /// <returns><see langword="true"/> when something sends them.</returns>
    public bool CanSend(FollowUpKind kind)
        => kind is not null && (kind.HandlerType is not null || _observers.Any(observer => observer.SendsStepsOf(kind)));
}
