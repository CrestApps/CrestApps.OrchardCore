namespace CrestApps.OrchardCore.Users.LegacyPasswords;

/// <summary>
/// Lets people who came from another system sign in with the password they had there. The hash of that system is kept,
/// protected by the keys of this site, until the first sign-in replaces it with the site's own hash, or until it expires.
/// </summary>
public interface ILegacyPasswordService
{
    /// <summary>
    /// Gets whether a password can be checked against a hash of another system.
    /// </summary>
    /// <param name="hash">The hash, as the other system stored it.</param>
    /// <returns><see langword="true"/> when its format is known.</returns>
    bool CanCarry(string hash);

    /// <summary>
    /// Makes what a user keeps as the password hash, so the password of the other system works at their first sign-in.
    /// </summary>
    /// <param name="userId">The user it is for. It is of no use to another one.</param>
    /// <param name="hash">The hash, as the other system stored it.</param>
    /// <param name="peppers">The secrets the other system may have added to every password before it made the hash.</param>
    /// <returns>The value for the password hash of the user.</returns>
    string Carry(string userId, string hash, IReadOnlyCollection<string> peppers = null);

    /// <summary>
    /// Gets whether the password hash of a user is one of another system, so the user has not signed in with it yet.
    /// </summary>
    /// <param name="passwordHash">The password hash of the user.</param>
    /// <returns><see langword="true"/> when it came from <see cref="Carry"/>.</returns>
    bool IsCarried(string passwordHash);

    /// <summary>
    /// Gets whether a user keeps exactly this hash of the other system, so an import that is done again knows whether the
    /// password was changed there meanwhile.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="passwordHash">The password hash of the user.</param>
    /// <param name="hash">The hash, as the other system stored it.</param>
    /// <param name="peppers">The secrets of the other system.</param>
    /// <returns><see langword="true"/> when <see cref="Carry"/> would change nothing but the time.</returns>
    bool Keeps(string userId, string passwordHash, string hash, IReadOnlyCollection<string> peppers = null);

    /// <summary>
    /// Counts the users whose password is still the one of another system.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The number of users.</returns>
    Task<int> CountAsync(CancellationToken cancellationToken = default);
}
