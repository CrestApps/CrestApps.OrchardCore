using CrestApps.OrchardCore.ContactCenter.Core.Models;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Reads a dialer profile by its id, also the built-in one that queued callbacks are dialed with.
/// </summary>
public sealed class DialerProfileReader
{
    private readonly IDialerProfileManager _profileManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="DialerProfileReader"/> class.
    /// </summary>
    /// <param name="profileManager">The stored profiles.</param>
    public DialerProfileReader(IDialerProfileManager profileManager)
    {
        _profileManager = profileManager;
    }

    /// <summary>
    /// Finds a profile.
    /// </summary>
    /// <param name="profileId">The profile's id.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<DialerProfile> FindAsync(string profileId, CancellationToken cancellationToken = default)
        => QueueCallbackDialerProfile.IsCallbackProfile(profileId)
            ? QueueCallbackDialerProfile.Create()
            : await _profileManager.FindByIdAsync(profileId, cancellationToken);
}
