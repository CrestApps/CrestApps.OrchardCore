using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Users.LegacyPasswords;

namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// Checks SHA-512 crypt hashes (<c>$6$</c>), which Linux and Moodle since version 4.3 use. The algorithm is the one of
/// Ulrich Drepper's "Unix crypt using SHA-256 and SHA-512".
/// </summary>
public sealed partial class Sha512CryptPasswordVerifier : ILegacyPasswordVerifier
{
    private const int HashSize = SHA512.HashSizeInBytes;
    private const int DefaultRounds = 5000;
    private const int MinimumRounds = 1000;

    // Moodle uses 10,000. This many take about a third of a second.
    private const int MaximumRounds = 200_000;

    private const string Alphabet = "./0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    /// <inheritdoc/>
    public bool CanVerify(string hash)
        => TryRead(hash, out _, out _);

    /// <inheritdoc/>
    public bool Verify(string hash, string password)
    {
        if (password is null || !TryRead(hash, out var rounds, out var salt))
        {
            return false;
        }

        var computed = Compute(Encoding.UTF8.GetBytes(password), Encoding.ASCII.GetBytes(salt), rounds);

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(hash[(hash.LastIndexOf('$') + 1)..]));
    }

    private static bool TryRead(string hash, out int rounds, out string salt)
    {
        rounds = DefaultRounds;
        salt = null;

        if (hash is null || Format().Match(hash) is not { Success: true } match)
        {
            return false;
        }

        if (match.Groups["rounds"] is { Success: true } group &&
            (!int.TryParse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out rounds) || rounds is < MinimumRounds or > MaximumRounds))
        {
            return false;
        }

        salt = match.Groups["salt"].Value;

        return true;
    }

    // The steps are those of the specification, which also has the test vectors.
    private static string Compute(byte[] password, byte[] salt, int rounds)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);

        hasher.AppendData(password);
        hasher.AppendData(salt);
        hasher.AppendData(password);

        var alternate = hasher.GetHashAndReset();

        hasher.AppendData(password);
        hasher.AppendData(salt);
        hasher.AppendData(Repeat(alternate, password.Length));

        for (var length = password.Length; length > 0; length >>= 1)
        {
            hasher.AppendData((length & 1) != 0 ? alternate : password);
        }

        var digest = hasher.GetHashAndReset();

        for (var count = 0; count < password.Length; count++)
        {
            hasher.AppendData(password);
        }

        var passwordBytes = Repeat(hasher.GetHashAndReset(), password.Length);

        for (var count = 0; count < 16 + digest[0]; count++)
        {
            hasher.AppendData(salt);
        }

        var saltBytes = Repeat(hasher.GetHashAndReset(), salt.Length);

        for (var round = 0; round < rounds; round++)
        {
            hasher.AppendData((round & 1) != 0 ? passwordBytes : digest);

            if (round % 3 != 0)
            {
                hasher.AppendData(saltBytes);
            }

            if (round % 7 != 0)
            {
                hasher.AppendData(passwordBytes);
            }

            hasher.AppendData((round & 1) != 0 ? digest : passwordBytes);
            hasher.GetHashAndReset(digest);
        }

        return Encode(digest);
    }

    private static byte[] Repeat(byte[] source, int length)
    {
        var result = new byte[length];

        for (var offset = 0; offset < length; offset += HashSize)
        {
            source.AsSpan(0, Math.Min(HashSize, length - offset)).CopyTo(result.AsSpan(offset));
        }

        return result;
    }

    // Three bytes that are 21 apart make four characters, the lowest six bits first; the last byte stands alone.
    private static string Encode(byte[] digest)
    {
        var text = new StringBuilder(86);

        for (var index = 0; index < 21; index++)
        {
            int[] places = [index, index + 21, index + 42];
            var turn = index % 3;

            Append(text, (digest[places[turn]] << 16) | (digest[places[(turn + 1) % 3]] << 8) | digest[places[(turn + 2) % 3]], 4);
        }

        Append(text, digest[63], 2);

        return text.ToString();
    }

    private static void Append(StringBuilder text, int value, int characters)
    {
        for (; characters > 0; characters--, value >>= 6)
        {
            text.Append(Alphabet[value & 0x3F]);
        }
    }

    // A salt has at most 16 characters, and the text after the last $ always has 86.
    [GeneratedRegex(@"\A\$6\$(rounds=(?<rounds>[0-9]{1,9})\$)?(?<salt>[^$:\n\s]{0,16})\$[./A-Za-z0-9]{86}\z", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex Format();
}
