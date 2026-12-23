namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// What a signer is told.
/// </summary>
/// <param name="Subject">The subject.</param>
/// <param name="Lines">The paragraphs before the text of the authorization.</param>
/// <param name="AuthorizationText">The text that was signed, or <see langword="null"/>.</param>
/// <param name="Url">The payer's page of the authorization, or <see langword="null"/> when the person can't open it or the site's address isn't known.</param>
/// <param name="LinkText">The words of the link.</param>
/// <param name="NoticeSubject">The subject of the notification. It can go out by e-mail too, so it differs from that of the e-mail.</param>
/// <param name="Notice">What a notification says, which can go out as a text message.</param>
/// <param name="NoticeWhenSent">What it says instead when the e-mail was sent, or <see langword="null"/> for the same.</param>
internal sealed record PaymentAuthorizationMessage(string Subject, IReadOnlyList<string> Lines, string AuthorizationText, string Url, string LinkText, string NoticeSubject, string Notice, string NoticeWhenSent = null)
{
    /// <summary>
    /// Gets the short text of a notification, with the link and without the text of the authorization.
    /// </summary>
    /// <returns>The text.</returns>
    public string ToNotice()
        => Url is null ? Notice : $"{Notice} {Url}";

    /// <summary>
    /// Gets the message as plain text.
    /// </summary>
    /// <returns>The text.</returns>
    public string ToText()
        => string.Join("\n\n", Lines.Append(AuthorizationText).Append(Url is null ? null : $"{LinkText}: {Url}").Where(line => !string.IsNullOrEmpty(line)));
}
