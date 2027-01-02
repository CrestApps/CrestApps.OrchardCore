namespace CrestApps.OrchardCore.Consent.Core.Services;

/// <summary>
/// Keeps a change of a person's wishes to tell the modules concerned.
/// </summary>
public interface IConsentChangeOutbox
{
    /// <summary>
    /// Keeps a change, in the same transaction as the change itself.
    /// </summary>
    /// <param name="channel">The channel it is about.</param>
    /// <param name="address">The address on the channel.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task for the operation.</returns>
    Task AddAsync(string channel, string address, ConsentChange change, CancellationToken cancellationToken = default);
}
