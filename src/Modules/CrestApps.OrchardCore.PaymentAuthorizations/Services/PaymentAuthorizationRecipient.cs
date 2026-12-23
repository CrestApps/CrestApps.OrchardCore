namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Someone who is told of an authorization.
/// </summary>
/// <param name="UserId">Their account, or <see langword="null"/>.</param>
/// <param name="Email">Their e-mail address, or <see langword="null"/>.</param>
/// <param name="CanOpen">Whether they can sign in and open the payer's page of the authorization.</param>
internal sealed record PaymentAuthorizationRecipient(string UserId, string Email, bool CanOpen);
