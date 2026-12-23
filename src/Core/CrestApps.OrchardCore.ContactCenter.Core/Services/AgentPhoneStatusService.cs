namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Combines the answers of the voice providers that know where their users' phones are registered: open when any says
/// so, closed when one says none is and none says otherwise, unknown when no provider knows. A tenant whose provider
/// cannot tell (no provider registers an <see cref="IAgentPhoneStatusProvider"/>) gets unknown, which routing treats as
/// reachable, exactly as before the check existed.
/// </summary>
internal sealed class AgentPhoneStatusService : IAgentPhoneStatusService
{
    private readonly IEnumerable<IAgentPhoneStatusProvider> _providers;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentPhoneStatusService"/> class.
    /// </summary>
    /// <param name="providers">The voice providers that can tell whether a user's phone is open.</param>
    public AgentPhoneStatusService(IEnumerable<IAgentPhoneStatusProvider> providers)
    {
        _providers = providers;
    }

    /// <inheritdoc/>
    public async Task<bool?> HasOpenPhoneAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        bool? open = null;

        foreach (var provider in _providers)
        {
            var status = await provider.HasOpenPhoneAsync(userId, cancellationToken);

            if (status == true)
            {
                return true;
            }

            open ??= status;
        }

        return open;
    }
}
