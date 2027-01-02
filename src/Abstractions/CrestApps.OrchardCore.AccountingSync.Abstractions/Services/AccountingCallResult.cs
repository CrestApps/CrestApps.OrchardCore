namespace CrestApps.OrchardCore.AccountingSync.Services;

/// <summary>
/// What a call to the accounting package came to.
/// </summary>
public sealed class AccountingCallResult
{
    /// <summary>
    /// Gets whether the package did what it was asked.
    /// </summary>
    public bool Succeeded { get; private init; }

    /// <summary>
    /// Gets the id of the record at the package, when one was found or created.
    /// </summary>
    public string ExternalId { get; private init; }

    /// <summary>
    /// Gets the name or number of the record at the package, when it has one.
    /// </summary>
    public string ExternalName { get; private init; }

    /// <summary>
    /// Gets why the call failed.
    /// </summary>
    public string Error { get; private init; }

    /// <summary>
    /// Gets whether trying again later may succeed (the package was down or busy), as opposed to a refusal.
    /// </summary>
    public bool CanRetry { get; private init; }

    /// <summary>
    /// Returns a success.
    /// </summary>
    /// <param name="externalId">The id of the record at the package.</param>
    /// <param name="externalName">The name or number of the record at the package.</param>
    /// <returns>The result.</returns>
    public static AccountingCallResult Success(string externalId, string externalName = null)
        => new() { Succeeded = true, ExternalId = externalId, ExternalName = externalName };

    /// <summary>
    /// Returns a failure.
    /// </summary>
    /// <param name="error">Why the call failed.</param>
    /// <param name="canRetry">Whether trying again later may succeed.</param>
    /// <returns>The result.</returns>
    public static AccountingCallResult Failure(string error, bool canRetry)
        => new() { Error = error, CanRetry = canRetry };
}
