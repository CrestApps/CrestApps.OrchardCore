namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// What a signer is told.
/// </summary>
/// <param name="Subject">The subject.</param>
/// <param name="Lines">The paragraphs before the text of the authorization.</param>
/// <param name="AuthorizationText">The text that was signed, or <see langword="null"/>.</param>
/// <param name="Url">The payer's page of the authorization, or <see langword="null"/> when the person can't open it or the site's address isn't known.</param>
/// <param name="LinkText">The words of the link.</param>
internal sealed record PaymentAuthorizationMessage(string Subject, IReadOnlyList<string> Lines, string AuthorizationText, string Url, string LinkText)
{
    /// <summary>
    /// Gets the message as plain text.
    /// </summary>
    /// <returns>The text.</returns>
    public string ToText()
        => string.Join("\n\n", Lines.Append(AuthorizationText).Append(Url is null ? null : $"{LinkText}: {Url}").Where(line => !string.IsNullOrEmpty(line)));
}
