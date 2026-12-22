using System.Globalization;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// Builds the files a bank sends with returned entries and notices of change, complete with their controls.
/// </summary>
internal static class AchReturnFiles
{
    private const int RecordLength = 94;
    private const string BankDfi = "02100002";

    /// <summary>
    /// One returned entry or notice of change.
    /// </summary>
    /// <param name="TraceNumber">The trace number of the original entry.</param>
    /// <param name="Code">The return or change code.</param>
    /// <param name="AmountCents">The amount of the original entry, in cents.</param>
    /// <param name="ReceivingDfi">The bank the original entry went to.</param>
    /// <param name="CorrectedData">The corrected data of a notice of change; empty for a return.</param>
    /// <param name="IsDebit">Whether the original entry collected.</param>
    /// <param name="AccountNumber">The account number the line carries; masked unless a test gives one.</param>
    /// <param name="BankTrace">The return's own trace number; made from its place in the file unless a test gives one.</param>
    internal sealed record Line(string TraceNumber, string Code, long AmountCents, string ReceivingDfi = BankDfi, string CorrectedData = null, bool IsDebit = false, string AccountNumber = "XXXX", string BankTrace = null);

    /// <summary>
    /// A return of an entry as the bank sends it.
    /// </summary>
    public static Line Return(AchOriginatedEntry entry, string code)
        => new(entry.TraceNumber, code, (long)(entry.Amount * 100), entry.RoutingNumber.Substring(0, 8), IsDebit: entry.IsDebit);

    /// <summary>
    /// A notice of change about an entry as the bank sends it.
    /// </summary>
    public static Line Notice(AchOriginatedEntry entry, string code, string correctedData)
        => new(entry.TraceNumber, code, 0, entry.RoutingNumber.Substring(0, 8), correctedData, entry.IsDebit);

    public static string Build(params Line[] lines)
    {
        var records = new List<string>
        {
            Pad("101 1123456789 0210000212611171530A094101CONTOSO LTD            FIRST BANK"),
            Pad("5200CONTOSO LTD                         1123456789PPDRETURN          261117   1" + BankDfi + "0000001"),
        };
        var number = 0;

        foreach (var line in lines)
        {
            number++;

            var bankTrace = line.BankTrace?.PadRight(15) ?? BankDfi + number.ToString("D7", CultureInfo.InvariantCulture);
            var isNotice = line.CorrectedData is not null;

            records.Add(("6" + (line.IsDebit ? "26" : "21") + line.ReceivingDfi + "1" + line.AccountNumber.PadRight(17)
                + line.AmountCents.ToString("D10", CultureInfo.InvariantCulture)).PadRight(78) + "1" + bankTrace);
            records.Add((((isNotice ? "798" : "799") + line.Code + line.TraceNumber).PadRight(27) + line.ReceivingDfi
                + (line.CorrectedData ?? string.Empty)).PadRight(79) + bankTrace);
        }

        var count = lines.Length * 2;
        var hash = (lines.Sum(line => long.Parse(line.ReceivingDfi, CultureInfo.InvariantCulture)) % 10_000_000_000).ToString("D10", CultureInfo.InvariantCulture);
        var debits = lines.Where(line => line.IsDebit).Sum(line => line.AmountCents).ToString("D12", CultureInfo.InvariantCulture);
        var credits = lines.Where(line => !line.IsDebit).Sum(line => line.AmountCents).ToString("D12", CultureInfo.InvariantCulture);
        var blocks = (records.Count + 2 + 9) / 10;

        records.Add(("8200" + count.ToString("D6", CultureInfo.InvariantCulture) + hash + debits + credits + "1123456789").PadRight(79) + BankDfi + "0000001");
        records.Add(Pad("9000001" + blocks.ToString("D6", CultureInfo.InvariantCulture) + count.ToString("D8", CultureInfo.InvariantCulture) + hash + debits + credits));

        while (records.Count % 10 != 0)
        {
            records.Add(new string('9', RecordLength));
        }

        return string.Join("\r\n", records) + "\r\n";
    }

    private static string Pad(string record)
        => record.PadRight(RecordLength);
}
