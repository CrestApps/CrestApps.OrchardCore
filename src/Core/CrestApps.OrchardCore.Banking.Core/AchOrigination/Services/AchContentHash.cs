using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Hashes ACH files so two copies of one file are recognized. The account numbers are blanked first: a hash that covered
/// them would let anyone who sees it check guesses of a number.
/// </summary>
public static class AchContentHash
{
    private const int AccountNumberStart = 12;
    private const int AccountNumberLength = 17;
    private const int CorrectedDataStart = 35;
    private const int CorrectedDataLength = 29;

    /// <summary>
    /// Hashes a file, whatever its line breaks are.
    /// </summary>
    /// <param name="text">The file.</param>
    /// <returns>The SHA-256 of the file with its account numbers blanked, in lowercase hexadecimal.</returns>
    public static string Compute(string text)
    {
        var builder = new StringBuilder();

        foreach (var line in (text ?? string.Empty).Split('\n'))
        {
            var record = line.TrimEnd('\r', ' ');

            if (record.Length == 0)
            {
                continue;
            }

            if (record.StartsWith('6'))
            {
                record = Blank(record, AccountNumberStart, AccountNumberLength);
            }
            else if (record.StartsWith("798", StringComparison.Ordinal))
            {
                record = Blank(record, CorrectedDataStart, CorrectedDataLength);
            }

            builder.Append(record).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static string Blank(string record, int start, int length)
    {
        if (record.Length <= start)
        {
            return record;
        }

        var end = Math.Min(record.Length, start + length);

        return string.Concat(record.AsSpan(0, start), new string('*', end - start), record.AsSpan(end));
    }
}
