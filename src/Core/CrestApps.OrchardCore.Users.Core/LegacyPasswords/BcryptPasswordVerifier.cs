using System.Globalization;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Users.LegacyPasswords;
using Org.BouncyCastle.Crypto.Generators;

namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// Checks bcrypt hashes, such as those of PHP's <c>password_hash</c> that Moodle used before version 4.3 (<c>$2y$</c>).
/// </summary>
public sealed partial class BcryptPasswordVerifier : ILegacyPasswordVerifier
{
    // Each step doubles the work: 14 takes about a second.
    private const int MaximumCost = 14;

    /// <inheritdoc/>
    public bool CanVerify(string hash)
        => hash is not null && Format().Match(hash) is { Success: true } match &&
            int.Parse(match.Groups["cost"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) is >= 4 and <= MaximumCost;

    /// <inheritdoc/>
    public bool Verify(string hash, string password)
        => CanVerify(hash) && password is not null && OpenBsdBCrypt.CheckPassword(hash, password.ToCharArray());

    [GeneratedRegex(@"\A\$2[aby]\$(?<cost>[0-9]{2})\$[./A-Za-z0-9]{53}\z", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex Format();
}
