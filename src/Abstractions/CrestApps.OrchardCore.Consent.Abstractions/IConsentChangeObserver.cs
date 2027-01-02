namespace CrestApps.OrchardCore.Consent;

/// <summary>
/// Is told when a person opts out or back in, so that a module can take back what it already planned for them. It isn't
/// what keeps a contact from happening: every path asks again right before it calls or sends.
/// </summary>
public interface IConsentChangeObserver
{
    /// <summary>
    /// Handles a change. It is called in the background, and again when it throws, so it must be safe to do twice.
    /// </summary>
    /// <param name="notice">The change.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task for the operation.</returns>
    Task ConsentChangedAsync(ConsentChangeNotice notice, CancellationToken cancellationToken = default);
}
