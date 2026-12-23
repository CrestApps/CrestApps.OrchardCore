using System.Globalization;

namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// Trace numbers: the eight digits of the originating bank followed by a seven-digit sequence number. A return or a
/// notification of change names its entry by trace number alone, so each sequence comes from a series kept per
/// originating bank and no two files reuse one.
/// </summary>
public static class AchTraceNumbers
{
    /// <summary>
    /// The largest sequence number: a series that passes it starts over at 1.
    /// </summary>
    public const long MaxSequence = 9_999_999;

    // Direct Deposit named the series before the ACH library had it. Sites keep their last number under this name, so
    // changing it would start their numbering over and repeat the trace numbers of files already sent.
    private const string SeriesPrefix = "Disbursements:Trace:";

    /// <summary>
    /// Returns the name of the number series that gives one originating bank's sequence numbers. Every feature that
    /// sends files through a bank, whether credits or debits, takes its numbers from this one series.
    /// </summary>
    /// <param name="originatingDfi">The eight digits of the originating bank.</param>
    /// <returns>The name of the series.</returns>
    /// <exception cref="ArgumentException">The originating bank does not have eight digits.</exception>
    public static string SeriesOf(string originatingDfi)
    {
        CheckOriginatingDfi(originatingDfi);

        return SeriesPrefix + originatingDfi;
    }

    /// <summary>
    /// Returns the originating bank of a routing number: its first eight digits.
    /// </summary>
    /// <param name="routingNumber">The routing number.</param>
    /// <returns>The eight digits.</returns>
    /// <exception cref="ArgumentException">The routing number does not have nine digits.</exception>
    public static string OriginatingDfiOf(string routingNumber)
    {
        var digits = new string((routingNumber ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

        if (digits.Length != 9)
        {
            throw new ArgumentException("The routing number must have 9 digits.", nameof(routingNumber));
        }

        return digits.Substring(0, 8);
    }

    /// <summary>
    /// Writes a trace number. A sequence past <see cref="MaxSequence"/> starts over at 1.
    /// </summary>
    /// <param name="originatingDfi">The eight digits of the originating bank.</param>
    /// <param name="sequence">The sequence number, from 1.</param>
    /// <returns>The fifteen-digit trace number.</returns>
    /// <exception cref="ArgumentException">The originating bank does not have eight digits, or the sequence is below
    /// 1.</exception>
    public static string Create(string originatingDfi, long sequence)
    {
        CheckOriginatingDfi(originatingDfi);
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);

        return originatingDfi + (((sequence - 1) % MaxSequence) + 1).ToString(CultureInfo.InvariantCulture).PadLeft(7, '0');
    }

    /// <summary>
    /// Reads a trace number.
    /// </summary>
    /// <param name="traceNumber">The trace number.</param>
    /// <param name="originatingDfi">The eight digits of the originating bank.</param>
    /// <param name="sequence">The sequence number.</param>
    /// <returns>Whether the trace number is fifteen digits.</returns>
    public static bool TryParse(string traceNumber, out string originatingDfi, out long sequence)
    {
        originatingDfi = null;
        sequence = 0;

        if (traceNumber is not { Length: 15 } || !traceNumber.All(char.IsAsciiDigit))
        {
            return false;
        }

        originatingDfi = traceNumber.Substring(0, 8);
        sequence = long.Parse(traceNumber.AsSpan(8), CultureInfo.InvariantCulture);

        return true;
    }

    private static void CheckOriginatingDfi(string originatingDfi)
    {
        ArgumentException.ThrowIfNullOrEmpty(originatingDfi);

        if (originatingDfi.Length != 8 || !originatingDfi.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("The originating bank must have 8 digits.", nameof(originatingDfi));
        }
    }
}
