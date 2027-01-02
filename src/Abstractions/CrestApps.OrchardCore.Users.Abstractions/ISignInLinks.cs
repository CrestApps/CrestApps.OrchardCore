namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Gives the addresses of the pages a person signs in with, for a link that leaves the site, such as one in an e-mail:
/// each on the site's base URL, and only where the page lets them in.
/// </summary>
public interface ISignInLinks
{
    /// <summary>
    /// Gets the address of the login page.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The address, or <see langword="null"/> when the site has no base URL.</returns>
    Task<string> GetSignInUrlAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the address of the page that e-mails a link to choose a password.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The address, or <see langword="null"/> when a new password does not let a person in.</returns>
    Task<string> GetPasswordResetUrlAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the address of the page that e-mails a code to sign in with.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The address, or <see langword="null"/> when the site does not offer it.</returns>
    Task<string> GetEmailCodeUrlAsync(CancellationToken cancellationToken = default);
}
