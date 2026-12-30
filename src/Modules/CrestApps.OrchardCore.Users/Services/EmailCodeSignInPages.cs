namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Registered while the "Sign in with an email code" feature is on, so what stays on without it (the hold on unproved
/// credentials, which the "Confirm email ownership" feature keeps) knows whether there are code pages to send a user to.
/// </summary>
public sealed class EmailCodeSignInPages
{
}
