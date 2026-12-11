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
    /// Turns one of the address's choices on or off, as a person did on the e-mail preferences page.
    /// </summary>
    /// <param name="address">The normalized address.</param>
    /// <param name="scope">The choice's scope, as <see cref="ListAsync"/> gave it.</param>
    /// <param name="on">Whether the person switched it on.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>What happened.</returns>
    Task<EmailPreferenceChange> SetAsync(string address, UnsubscribeScope scope, bool on, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns one of the address's choices on or off, saying where the person made the change and, when they are signed
    /// in with an account whose confirmed e-mail is the address, who they are. A source that keeps evidence of consent
    /// (such as a mailing list) records it, and may skip a confirmation e-mail the account already proves. A source that
    /// doesn't need the context can leave this to <see cref="SetAsync(string, UnsubscribeScope, bool, CancellationToken)"/>.
    /// </summary>
    /// <param name="address">The normalized address.</param>
    /// <param name="scope">The choice's scope, as <see cref="ListAsync"/> gave it.</param>
    /// <param name="on">Whether the person switched it on.</param>
    /// <param name="context">Where and by whom the change was made.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>What happened.</returns>
    Task<EmailPreferenceChange> SetAsync(string address, UnsubscribeScope scope, bool on, EmailPreferenceContext context, CancellationToken cancellationToken = default)
        => SetAsync(address, scope, on, cancellationToken);
}

/// <summary>
/// Where and by whom an e-mail preference was changed, kept by the sources that record evidence of consent.
/// </summary>
public sealed class EmailPreferenceContext
{
    /// <summary>
    /// The context of a change made on the e-mail preferences page an unsubscribe link opened: the link proves only that
    /// the person got an e-mail at the address.
    /// </summary>
    public static readonly EmailPreferenceContext PreferencesPage = new()
    {
        Origin = EmailPreferenceOrigins.PreferencesPage,
    };

    /// <summary>
    /// Gets how the person made the change (see <see cref="EmailPreferenceOrigins"/>); the list is open.
    /// </summary>
    public string Origin { get; init; } = EmailPreferenceOrigins.PreferencesPage;

    /// <summary>
    /// Gets where the person made the change, kept as consent evidence, such as the page's path; <see langword="null"/>
    /// lets the source name the page.
    /// </summary>
    public string Form { get; init; }

    /// <summary>
    /// Gets the id of the signed-in user who made the change, when the address is that user's confirmed account e-mail
    /// (see <see cref="AddressProvenByAccount"/>); otherwise <see langword="null"/>.
    /// </summary>
    public string UserId { get; init; }

    /// <summary>
    /// Gets whether the address is the confirmed e-mail of <see cref="UserId"/>'s account, so the change needs no other
    /// proof that the person owns the address.
    /// </summary>
    public bool AddressProvenByAccount { get; init; }

    /// <summary>
    /// Gets the network address of the request, kept as consent evidence; <see langword="null"/> lets the source read
    /// the current request's.
    /// </summary>
    public string ClientAddress { get; init; }

    /// <summary>
    /// Gets the user agent of the request, kept as consent evidence; <see langword="null"/> lets the source read the
    /// current request's.
    /// </summary>
    public string UserAgent { get; init; }
}

/// <summary>
/// Well-known ways a person changes their e-mail preferences. The list is open.
/// </summary>
public static class EmailPreferenceOrigins
{
    /// <summary>
    /// The e-mail preferences page, opened from an unsubscribe link.
    /// </summary>
    public const string PreferencesPage = "PreferencesPage";

    /// <summary>
    /// The signed-in person asked the site's AI assistant to change their own preferences.
    /// </summary>
    public const string Assistant = "Assistant";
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
