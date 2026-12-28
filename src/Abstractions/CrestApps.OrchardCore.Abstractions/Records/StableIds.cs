using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Makes a record's id from what it stands for, so making it again gives the same id and finds the record already
/// stored instead of adding it twice.
/// </summary>
public static class StableIds
{
    private const int Length = 26;
    private const string Alphabet = "0123456789abcdefghjkmnpqrstvwxyz";

    /// <summary>
    /// Returns the id for something.
    /// </summary>
    /// <param name="parts">What identifies it; the same parts always give the same id.</param>
    /// <returns>A 26-character id.</returns>
    public static string From(params string[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', parts.Select(part => part ?? string.Empty))));

        return string.Create(Length, hash, static (id, bytes) =>
        {
            for (var index = 0; index < id.Length; index++)
            {
                id[index] = Alphabet[bytes[index] % Alphabet.Length];
            }
        });
    }
}
