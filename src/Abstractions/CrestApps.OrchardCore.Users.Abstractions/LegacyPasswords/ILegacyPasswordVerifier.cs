namespace CrestApps.OrchardCore.Users.LegacyPasswords;

/// <summary>
/// Checks a password against a hash another system made, in one of the formats such systems use.
/// </summary>
public interface ILegacyPasswordVerifier
{
    /// <summary>
    /// Gets whether the hash is in this format and takes no more work than a sign-in may cost. A hash comes from a file
    /// of another system, which could ask for hours of it.
    /// </summary>
    /// <param name="hash">The hash, as the other system stored it.</param>
    /// <returns><see langword="true"/> when <see cref="Verify"/> can check a password against it.</returns>
    bool CanVerify(string hash);

    /// <summary>
    /// Checks a password.
    /// </summary>
    /// <param name="hash">A hash that <see cref="CanVerify"/> accepts.</param>
    /// <param name="password">The password.</param>
    /// <returns><see langword="true"/> when the hash was made of it.</returns>
    bool Verify(string hash, string password);
}
