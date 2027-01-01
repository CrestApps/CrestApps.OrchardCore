using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The ids of the reference company's records. A record's id is worked out from its kind and its key in the source tables, so
/// a table, an answer or a task can name a record, and two sites give it the same id.
/// </summary>
public static class ReferenceId
{
    private const string Alphabet = "0123456789abcdefghjkmnpqrstvwxyz";
    private const int Length = 26;

    /// <summary>
    /// Returns the id of a record: 26 characters, as Orchard Core makes them.
    /// </summary>
    /// <param name="kind">The kind of record, such as <c>invoice</c>.</param>
    /// <param name="key">The record's key in its table, such as <c>northwest-clinic-nov</c>.</param>
    /// <returns>The id.</returns>
    public static string For(string kind, string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);
        ArgumentException.ThrowIfNullOrEmpty(key);

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}:{key}"));
        var value = new BigInteger(hash.AsSpan(0, 16), isUnsigned: true);
        var characters = new char[Length];

        // The first character always is 4, as in the ids Orchard Core makes; the other 25 hold 125 bits of the hash.
        for (var i = Length - 1; i > 0; i--)
        {
            characters[i] = Alphabet[(int)(value % 32)];
            value /= 32;
        }

        characters[0] = '4';

        return new string(characters);
    }
}
