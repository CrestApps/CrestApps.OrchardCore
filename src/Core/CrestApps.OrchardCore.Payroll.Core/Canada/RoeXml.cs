using System.Globalization;
using System.Text;
using System.Xml;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Who a record of employment is about and who issues it, as the payroll extract writes them.
/// </summary>
/// <param name="BusinessNumber">The employer's business number with its payroll account (block 5).</param>
/// <param name="Sin">The person's social insurance number (block 8).</param>
/// <param name="FirstName">The person's given name (block 9).</param>
/// <param name="LastName">The person's surname (block 9).</param>
/// <param name="AddressLines">The person's address, up to three lines (block 9).</param>
/// <param name="PostalCode">The person's postal code (block 9).</param>
/// <param name="ContactFirstName">The given name of the contact (block 16).</param>
/// <param name="ContactLastName">The surname of the contact (block 16).</param>
/// <param name="ContactPhone">The phone number of the contact (blocks 16 and 21).</param>
/// <param name="PayrollReference">The employer's reference for the person (block 3).</param>
public sealed record RoeXmlParties(string BusinessNumber, string Sin, string FirstName, string LastName, IReadOnlyList<string> AddressLines, string PostalCode, string ContactFirstName, string ContactLastName, string ContactPhone, string PayrollReference);

/// <summary>
/// Writes records of employment as the payroll extract ROE Web takes (XML, file version W-2.0): a header and a ROE for
/// each record, its blocks named by number. The names could not be compared with Service Canada's
/// PayrollExtractXmlV2.xsd, so a file is checked with <see cref="AgencyXmlSchemas"/> when that schema is on the site.
/// </summary>
public static class RoeXml
{
    /// <summary>The name of the schema the file follows.</summary>
    public const string SchemaName = "PayrollExtractXmlV2.xsd";

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// Writes a file.
    /// </summary>
    /// <param name="records">The records, each with its parties.</param>
    /// <returns>The XML, for UTF-8.</returns>
    public static string Write(IReadOnlyList<(RecordOfEmployment Record, RoeXmlParties Parties)> records)
    {
        ArgumentNullException.ThrowIfNull(records);

        using var stream = new MemoryStream();

        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false) }))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("ROEHEADER");
            writer.WriteAttributeString("FileVersion", "W-2.0");
            writer.WriteAttributeString("SoftwareVendor", "CrestApps");
            writer.WriteAttributeString("ProductName", "CrestApps Payroll");

            foreach (var (record, parties) in records)
            {
                Write(writer, record, parties);
            }

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Write(XmlWriter writer, RecordOfEmployment record, RoeXmlParties parties)
    {
        writer.WriteStartElement("ROE");
        writer.WriteAttributeString("PrintingLanguage", record.French ? "F" : "E");

        // A draft: the person who sends it reads it in ROE Web and issues it there.
        writer.WriteAttributeString("Issue", "D");

        Optional(writer, "B2", record.AmendsSerialNumber);
        Optional(writer, "B3", Cut(parties.PayrollReference, 15));
        writer.WriteElementString("B5", CanadaFilingSums.Normalize(parties.BusinessNumber));
        writer.WriteElementString("B6", PeriodType(record));
        writer.WriteElementString("B8", Digits(parties.Sin));

        writer.WriteStartElement("B9");
        writer.WriteElementString("FN", Cut(parties.FirstName, 20));
        writer.WriteElementString("LN", Cut(parties.LastName, 28));

        for (var i = 0; i < Math.Min(3, parties.AddressLines?.Count ?? 0); i++)
        {
            Optional(writer, FormattableString.Invariant($"A{i + 1}"), Cut(parties.AddressLines[i], 35));
        }

        Optional(writer, "PC", CanadaFilingSums.Normalize(parties.PostalCode));
        writer.WriteEndElement();

        writer.WriteElementString("B10", Day(record.FirstDayWorked));
        writer.WriteElementString("B11", Day(record.LastDayPaid));
        writer.WriteElementString("B12", Day(record.FinalPeriodEnd));
        Optional(writer, "B13", Cut(record.Occupation, 40));

        writer.WriteStartElement("B14");
        writer.WriteElementString("CD", record.Recall switch { RecordOfEmploymentRecall.Date => "Y", RecordOfEmploymentRecall.NotReturning => "N", _ => "U" });

        if (record.Recall == RecordOfEmploymentRecall.Date && record.RecallDate is { } back)
        {
            writer.WriteElementString("DT", Day(back));
        }

        writer.WriteEndElement();

        // Whole hours, the way the block takes them.
        writer.WriteElementString("B15A", Math.Round(record.TotalHours, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture));
        writer.WriteElementString("B15B", Money(record.TotalEarnings));

        writer.WriteStartElement("B15C");

        for (var i = 0; i < record.Periods.Count; i++)
        {
            writer.WriteStartElement("PP");
            writer.WriteAttributeString("nbr", (i + 1).ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString("AMT", Money(record.Periods[i].Earnings));
            writer.WriteEndElement();
        }

        writer.WriteEndElement();

        var phone = Digits(parties.ContactPhone);

        phone = phone.Length > 10 ? phone[^10..] : phone;

        writer.WriteStartElement("B16");
        writer.WriteElementString("CD", record.ReasonCode?.Trim().ToUpperInvariant());
        Optional(writer, "FN", Cut(parties.ContactFirstName, 20));
        Optional(writer, "LN", Cut(parties.ContactLastName, 28));

        if (phone.Length == 10)
        {
            writer.WriteElementString("AC", phone[..3]);
            writer.WriteElementString("TEL", phone[3..]);
        }

        writer.WriteEndElement();

        if (record.VacationPay > 0)
        {
            Payment(writer, "B17A", "VP", record.VacationPay);
        }

        if (record.OtherMoney > 0)
        {
            Payment(writer, "B17C", "OM", record.OtherMoney);
        }

        Optional(writer, "B18", Cut(record.Comments, 160));
        writer.WriteElementString("B20", record.French ? "F" : "E");
        writer.WriteEndElement();
    }

    private static void Payment(XmlWriter writer, string block, string element, decimal amount)
    {
        writer.WriteStartElement(block);
        writer.WriteStartElement(element);
        writer.WriteAttributeString("nbr", "1");
        writer.WriteElementString("AMT", Money(amount));
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    /// <summary>
    /// Gets the letter of a pay period type (block 6), or <see langword="null"/> for one a record can't have.
    /// </summary>
    /// <param name="frequency">The pay frequency.</param>
    /// <returns>The letter.</returns>
    public static string PeriodTypeOf(PayFrequency frequency)
        => frequency switch
        {
            PayFrequency.Weekly => "W",
            PayFrequency.Biweekly => "B",
            PayFrequency.SemiMonthly => "S",
            PayFrequency.Monthly => "M",
            PayFrequency.FourWeekly => "H",
            _ => null,
        };

    private static string PeriodType(RecordOfEmployment record)
        => PeriodTypeOf(record.Frequency) ?? throw new InvalidOperationException("A record of employment is for weekly, two-weekly, four-weekly, semi-monthly or monthly pay.");

    private static string Day(DateOnly day)
        => day.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static string Money(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    private static string Digits(string value)
        => new([.. (value ?? string.Empty).Where(char.IsAsciiDigit)]);

    private static string Cut(string value, int length)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim() is { } text && text.Length > length ? text[..length] : value.Trim();

    private static void Optional(XmlWriter writer, string name, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            writer.WriteElementString(name, value);
        }
    }
}
