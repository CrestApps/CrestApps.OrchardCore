using System.Security.Claims;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Asks the signed-in person for their password again where no page can: in a chat, or in an application that is connected
/// to their account with a token, such as an MCP client. The person gets a link to a page of the site, types the password
/// there, and the confirmation counts for them on that connection for <see cref="IPasswordConfirmation.Window"/>. The
/// password never passes through the chat or the application.
/// </summary>
public interface IConnectionPasswordConfirmation
{
    /// <summary>
    /// Returns whether the person confirmed their password within <see cref="IPasswordConfirmation.Window"/>, in the
    /// browser of the current request or for its connection.
    /// </summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when they did.</returns>
    Task<bool> IsConfirmedAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the absolute URL of the page where the person confirms their password for the connection of the current
    /// request. The link works for that person only, and for <see cref="IPasswordConfirmation.Window"/>.
    /// </summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The URL, or <see langword="null"/> when the request has no connection to confirm for.</returns>
    Task<string> GetConfirmationUrlAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads who asks from the token of a confirmation URL.
    /// </summary>
    /// <param name="user">The person who opened the page.</param>
    /// <param name="token">The token.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Who asks, or <see langword="null"/> when the link has expired or is another person's.</returns>
    Task<PasswordConfirmationRequest> ReadAsync(ClaimsPrincipal user, string token, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that the person just typed their password for the connection a token names.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="token">The token of the confirmation URL.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the link has expired or is another person's.</returns>
    Task<bool> ConfirmAsync(ClaimsPrincipal user, string token, CancellationToken cancellationToken = default);
}
