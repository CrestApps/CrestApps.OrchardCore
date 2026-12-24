namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Tells whether a user has a phone open that a call can ring, by asking every voice provider that can tell. The agent's
/// screens warn with it, routing gives no calls to an agent it says has none, and the agent availability report explains
/// an agent with it, so the three always agree.
/// </summary>
public interface IAgentPhoneStatusService
{
    /// <summary>
    /// Returns whether a phone of the user's is open.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when any provider says one is open, <see langword="false"/> when a provider says
    /// none is and no provider says otherwise, and <see langword="null"/> when no provider can tell.</returns>
    Task<bool?> HasOpenPhoneAsync(string userId, CancellationToken cancellationToken = default);
}
