using System.Collections.Concurrent;
using CrestApps.OrchardCore.Telephony;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The browser phone credentials of a provider that remembers whose it took away.
/// </summary>
public sealed class RecordingCredentialRevoker : ISoftPhoneCredentialRevoker
{
    /// <inheritdoc/>
    public string ProviderName => "Recording";

    /// <summary>
    /// Gets the users whose credentials were taken away.
    /// </summary>
    public ConcurrentQueue<string> UserIds { get; } = [];

    /// <inheritdoc/>
    public Task<int> RevokeForUserAsync(string userId, string reason, CancellationToken cancellationToken = default)
    {
        UserIds.Enqueue(userId);

        return Task.FromResult(1);
    }
}
