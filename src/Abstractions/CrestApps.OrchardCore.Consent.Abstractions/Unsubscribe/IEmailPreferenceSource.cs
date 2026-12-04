namespace CrestApps.OrchardCore.Consent.Unsubscribe;

/// <summary>
/// Offers an address's choices on the e-mail preferences page, each with a switch, such as every mailing list the address
/// is on, and applies a switch the person changed. The page shows the choices of every source.
/// </summary>
/// <remarks>
/// The page proves only that the person got an e-mail at the address, and a link can be forwarded: a source turns a
/// choice on through its own rules (a list the person left asks them to confirm again by e-mail).
/// </remarks>
public interface IEmailPreferenceSource
{
    /// <summary>
    /// Returns the choices of an address.
    /// </summary>
    /// <param name="address">The normalized address.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The choices, in the order they are shown.</returns>
    Task<IReadOnlyList<EmailPreferenceChoice>> ListAsync(string address, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns one of the address's choices on or off.
    /// </summary>
    /// <param name="address">The normalized address.</param>
    /// <param name="scope">The choice's scope, as <see cref="ListAsync"/> gave it.</param>
    /// <param name="on">Whether the person switched it on.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>What happened.</returns>
    Task<EmailPreferenceChange> SetAsync(string address, UnsubscribeScope scope, bool on, CancellationToken cancellationToken = default);
}

/// <summary>
/// One choice of the e-mail preferences page, such as a mailing list.
/// </summary>
public sealed class EmailPreferenceChoice
{
    /// <summary>
    /// Gets what the choice is about; the same kinds as an unsubscribe link's scope.
    /// </summary>
    public UnsubscribeScope Scope { get; init; }

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public string Title { get; init; }

    /// <summary>
    /// Gets what the person gets, when known.
    /// </summary>
    public string Description { get; init; }

    /// <summary>
    /// Gets whether the address gets it now, or waits for its confirmation.
    /// </summary>
    public bool IsOn { get; init; }

    /// <summary>
    /// Gets whether the address waits for the person to confirm it.
    /// </summary>
    public bool AwaitsConfirmation { get; init; }
}

/// <summary>
/// What switching a choice did.
/// </summary>
public enum EmailPreferenceChange
{
    /// <summary>
    /// Nothing changed.
    /// </summary>
    Unchanged = 0,

    /// <summary>
    /// The choice is on or off as the person asked.
    /// </summary>
    Changed = 1,

    /// <summary>
    /// The choice waits for the person to confirm by the e-mail just sent.
    /// </summary>
    ConfirmationSent = 2,

    /// <summary>
    /// The choice could not be turned on, such as for an address that can't be mailed.
    /// </summary>
    Refused = 3,
}
