namespace CrestApps.OrchardCore.SensitiveData;

/// <summary>
/// Makes keyed hashes of personal values: an HMAC with a random key made once per tenant, so a value can be matched
/// later without keeping it, and the hashes of one tenant don't match another's, nor can a guess of the key undo them.
/// </summary>
public interface IKeyedHasher
{
    /// <summary>
    /// Returns the keyed hash of a value for a purpose; the same value gives another hash for another purpose.
    /// </summary>
    /// <param name="purpose">What the hash is for, such as <c>MailingLists.ConsentAddress</c>.</param>
    /// <param name="value">The value, already normalized by the caller.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The hash in upper-case hexadecimal, or <see langword="null"/> for an empty value.</returns>
    Task<string> HashAsync(string purpose, string value, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the tenant's key when it has none yet. A module's migration calls it, so the key is never first made in a
    /// busy request.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that completes when the key exists.</returns>
    Task EnsureKeyAsync(CancellationToken cancellationToken = default);
}
