using System.Threading.RateLimiting;

namespace CrestApps.OrchardCore.AgenticCommerce.Ucp;

/// <summary>
/// Limits how many new profiles requests from unknown UCP platforms may make the store fetch, per client address:
/// <see cref="PermitsPerMinute"/> a minute. A profile the store already has (or knows it can't read) doesn't count.
/// </summary>
/// <remarks>
/// UCP finds an unknown platform's key in its profile, so with the setting that lets unknown UCP platforms buy on, a
/// signed request makes the store fetch the profile it names before the signature can be checked. The limit is kept in
/// memory on each server, per tenant.
/// </remarks>
public sealed class UcpProfileFetchLimiter : IDisposable
{
    /// <summary>
    /// How many new profiles one client address may make the store fetch in a minute.
    /// </summary>
    public const int PermitsPerMinute = 10;

    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(address =>
        RateLimitPartition.GetFixedWindowLimiter(address, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = PermitsPerMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        }));

    /// <summary>
    /// Takes one fetch for a client address, or returns <see langword="false"/> when it has made its share this minute.
    /// </summary>
    /// <param name="clientAddress">The client's IP address, or <see langword="null"/>.</param>
    public bool TryAcquire(string clientAddress)
    {
        using var lease = _limiter.AttemptAcquire(clientAddress ?? string.Empty);

        return lease.IsAcquired;
    }

    /// <inheritdoc />
    public void Dispose()
        => _limiter.Dispose();
}
