using Microsoft.AspNetCore.Identity;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// Checks the password of a user who came from another system, and leaves every other one to the hasher it wraps. ASP.NET
/// Core Identity makes the site's own hash after the first success, because the answer says that it has to. Its rules for
/// wrong passwords, such as the lockout, and the second factor apply as for everybody.
/// </summary>
public sealed class LegacyPasswordHasher : IPasswordHasher<IUser>
{
    private readonly IPasswordHasher<IUser> _inner;
    private readonly LegacyPasswordService _passwords;

    /// <summary>
    /// Initializes a new instance of the <see cref="LegacyPasswordHasher"/> class.
    /// </summary>
    /// <param name="inner">The hasher of the site.</param>
    /// <param name="passwords">The passwords of other systems.</param>
    public LegacyPasswordHasher(IPasswordHasher<IUser> inner, LegacyPasswordService passwords)
    {
        _inner = inner;
        _passwords = passwords;
    }

    /// <inheritdoc/>
    public string HashPassword(IUser user, string password)
        => _inner.HashPassword(user, password);

    /// <inheritdoc/>
    public PasswordVerificationResult VerifyHashedPassword(IUser user, string hashedPassword, string providedPassword)
    {
        if (!_passwords.IsCarried(hashedPassword))
        {
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }

        return _passwords.Verify((user as User)?.UserId, hashedPassword, providedPassword)
            ? PasswordVerificationResult.SuccessRehashNeeded
            : PasswordVerificationResult.Failed;
    }
}
