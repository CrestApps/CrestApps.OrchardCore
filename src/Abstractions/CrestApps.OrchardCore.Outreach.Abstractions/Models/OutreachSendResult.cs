namespace CrestApps.OrchardCore.Outreach.Models;

/// <summary>
/// The outcome of sending one message. A sender throws instead when the failure is transient, so the batch is retried.
/// </summary>
public sealed class OutreachSendResult
{
    private static readonly OutreachSendResult _success = new() { Succeeded = true };
    private static readonly OutreachSendResult _queued = new() { Succeeded = true, IsQueued = true };

    /// <summary>
    /// Gets whether the message was accepted for delivery.
    /// </summary>
    public bool Succeeded { get; init; }

    /// <summary>
    /// Gets whether the message was accepted but is not sent yet: the channel holds it back (the sending address is at
    /// its limit, or the provider was briefly unreachable) and sends it later itself. The run counts it as sent, and as
    /// queued beside it (<see cref="OutreachRun.Queued"/>).
    /// </summary>
    public bool IsQueued { get; init; }

    /// <summary>
    /// Gets why the message was not sent.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Returns a successful result.
    /// </summary>
    /// <returns>The result.</returns>
    public static OutreachSendResult Success()
        => _success;

    /// <summary>
    /// Returns the result of a message the channel accepted and sends later itself.
    /// </summary>
    /// <returns>The result.</returns>
    public static OutreachSendResult Queued()
        => _queued;

    /// <summary>
    /// Returns a failed result.
    /// </summary>
    /// <param name="error">Why the message was not sent.</param>
    /// <returns>The result.</returns>
    public static OutreachSendResult Failure(string error)
        => new() { Error = error };
}
