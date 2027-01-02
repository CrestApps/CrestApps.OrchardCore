namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// The outcome of a sign-in.
/// </summary>
/// <param name="Succeeded">Whether the address is signed in.</param>
/// <param name="Account">The mailbox that consented, as the provider reported it.</param>
/// <param name="Error">What went wrong, for the person, never with a token.</param>
public sealed record EmailOAuthSignInResult(bool Succeeded, string Account, string Error);
