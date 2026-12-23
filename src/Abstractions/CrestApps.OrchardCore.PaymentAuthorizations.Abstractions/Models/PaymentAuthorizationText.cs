namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// The text of an authorization, written for one payer.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Text">The plain text.</param>
/// <param name="Version">The version of the template it was written from.</param>
public sealed record PaymentAuthorizationText(string Title, string Text, string Version);
