namespace CrestApps.OrchardCore.Telephony;

/// <summary>
/// Implemented by a provider that shows a number of its own when a call names none, so the outbound rules judge the
/// number the person will really see.
/// </summary>
public interface IDefaultCallerIdProvider
{
    /// <summary>
    /// Gets the number shown when a call names none.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number, or <see langword="null"/> when the carrier decides.</returns>
    ValueTask<string> GetDefaultCallerIdAsync(CancellationToken cancellationToken = default);
}
