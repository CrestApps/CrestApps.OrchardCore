using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// The fixed rules of a Nacha file: the record length, the blocking factor, the line break between records, the field
/// limits, and the characters a field may hold.
/// </summary>
public static class AchFormat
{
    /// <summary>
    /// The length of every record.
    /// </summary>
    public const int RecordLength = 94;

    /// <summary>
    /// The number of records in a block: the file ends with lines of nines that fill its last block.
    /// </summary>
    public const int BlockingFactor = 10;

    /// <summary>
    /// The line break the writer puts after every record.
    /// </summary>
    public const string LineBreak = "\r\n";

    /// <summary>
    /// The longest account number an entry holds: a longer one is refused, never cut.
    /// </summary>
    public const int MaxAccountNumberLength = 17;

    /// <summary>
    /// The largest amount of one same-day entry, in cents: one million dollars.
    /// </summary>
    public const long SameDayEntryLimitCents = 100_000_000;

    /// <summary>
    /// The file id modifiers in the order the files of one day use them: A to Z, then 0 to 9.
    /// </summary>
    public const string FileIdModifiers = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    /// <summary>
    /// Returns the file id modifier of the file made after a number of files the same day: A, then B to Z, then 0 to 9.
    /// </summary>
    /// <param name="filesAlreadyToday">How many files were made that day.</param>
    /// <returns>The modifier.</returns>
    public static char FileIdModifier(int filesAlreadyToday)
        => FileIdModifiers[Math.Clamp(filesAlreadyToday, 0, FileIdModifiers.Length - 1)];

    /// <summary>
    /// Keeps the characters a Nacha field may hold, in upper case: letters without their accents, digits, spaces and
    /// the marks <c>- . , &amp; / '</c>. Any other character becomes a space, and the result is trimmed.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The cleaned text, or an empty string.</returns>
    public static string Clean(string value)
        => Clean(value, character => character is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or ' ' or '-' or '.' or ',' or '&' or '/' or '\'');

    /// <summary>
    /// Keeps the characters payment related information may hold, in upper case: letters without their accents and every
    /// other printable ASCII character, so the separators of a tax payment or remittance record, such as <c>*</c> and
    /// <c>\</c>, are kept. Any other character, a line break included, becomes a space, and the result is trimmed.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The cleaned text, or an empty string.</returns>
    public static string CleanPaymentInformation(string value)
        => Clean(value, character => character is >= ' ' and <= '~');

    /// <summary>
    /// Keeps the digits of a routing or account number, cleaned as <see cref="Clean(string)"/> does, without spaces.
    /// </summary>
    /// <param name="accountNumber">The account number.</param>
    /// <returns>The account number as an entry holds it.</returns>
    public static string CleanAccountNumber(string accountNumber)
        => Clean(accountNumber).Replace(" ", string.Empty, StringComparison.Ordinal);

    private static string Clean(string value, Func<char, bool> isAllowed)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);

        foreach (var character in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var upper = char.ToUpperInvariant(character);

            builder.Append(isAllowed(upper) ? upper : ' ');
        }

        return builder.ToString().Trim();
    }
}
