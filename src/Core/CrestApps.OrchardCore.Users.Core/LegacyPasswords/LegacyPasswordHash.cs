using System.Buffers.Binary;
using System.Text;

namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// The value a user has as the password hash until the first sign-in with the password of another system: a mark, the
/// time it expires, and the protected hash. It is Base64 that begins with a version ASP.NET Core Identity does not know,
/// so when nobody here reads it, Identity says that the password is wrong and does not fail.
/// </summary>
internal static class LegacyPasswordHash
{
    private const int ExpiryOffset = 6;
    private const int TextOffset = ExpiryOffset + sizeof(long);

    // Six bytes are eight characters of Base64, so every value begins with the same text.
    private static ReadOnlySpan<byte> Mark => "Legcy1"u8;

    private static readonly string _prefix = Convert.ToBase64String(Mark);

    public static bool IsMarked(string value)
        => value is not null && value.StartsWith(_prefix, StringComparison.Ordinal);

    public static string Write(DateTime expiresUtc, string protectedText)
    {
        var bytes = new byte[TextOffset + Encoding.UTF8.GetByteCount(protectedText)];

        Mark.CopyTo(bytes);
        BinaryPrimitives.WriteInt64BigEndian(bytes.AsSpan(ExpiryOffset), expiresUtc.Ticks);
        Encoding.UTF8.GetBytes(protectedText, bytes.AsSpan(TextOffset));

        return Convert.ToBase64String(bytes);
    }

    public static bool TryRead(string value, out DateTime expiresUtc, out string protectedText)
    {
        expiresUtc = default;
        protectedText = null;

        if (!IsMarked(value))
        {
            return false;
        }

        var bytes = new byte[value.Length];

        if (!Convert.TryFromBase64String(value, bytes, out var length) || length <= TextOffset)
        {
            return false;
        }

        var ticks = BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(ExpiryOffset));

        if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks)
        {
            return false;
        }

        expiresUtc = new DateTime(ticks, DateTimeKind.Utc);
        protectedText = Encoding.UTF8.GetString(bytes, TextOffset, length - TextOffset);

        return true;
    }
}
