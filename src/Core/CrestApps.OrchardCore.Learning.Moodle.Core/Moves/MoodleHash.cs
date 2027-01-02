using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Hashes the values of a record, to see later whether it changed.
/// </summary>
public static class MoodleHash
{
    /// <summary>
    /// Hashes values.
    /// </summary>
    /// <param name="values">The values, in an order that stays the same.</param>
    /// <returns>The hash.</returns>
    public static string Of(params IEnumerable<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        // The length of each value is part of what is hashed, so two values never read as one.
        var text = new StringBuilder();

        foreach (var value in values)
        {
            text.Append(value?.Length ?? -1).Append(':').Append(value);
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
