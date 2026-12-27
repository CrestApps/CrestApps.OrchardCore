namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// The site user an e-mail address belongs to.
/// </summary>
/// <param name="UserId">The user's id.</param>
/// <param name="IsConfirmed">Whether the user confirmed the address. One who only typed it in may have typed somebody
/// else's, so their account stands for nobody's e-mail.</param>
/// <param name="CanSignIn">Whether the account is enabled and not locked out.</param>
public sealed record TicketEmailUser(string UserId, bool IsConfirmed, bool CanSignIn);
