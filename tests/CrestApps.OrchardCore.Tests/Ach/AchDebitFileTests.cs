using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;

using static CrestApps.OrchardCore.Tests.Ach.AchCreditFileTests;

namespace CrestApps.OrchardCore.Tests.Ach;

/// <summary>
/// Files of debits: PPD, CCD and WEB batches with service class 225, debit prenotes, offsets that credit the
/// originator, mixed batches, same-day batches, payment related addenda, and the counts, hashes and block fill.
/// </summary>
public sealed class AchDebitFileTests
{
    private static readonly AchFileWriter _writer = new();

    [Theory]
    [InlineData(AchSecCodes.Ppd)]
    [InlineData(AchSecCodes.Ccd)]
    [InlineData(AchSecCodes.Web)]
    public void Write_ADebitBatch_UsesServiceClass225AndTheDebitCodes(string secCode)
    {
        // Arrange
        var request = Request();
        request.Batches[0] = Batch(secCode);
        request.Batches[0].Entries.Add(Person("a", "021000021", 2500, debit: true));
        request.Batches[0].Entries.Add(Person("b", "011000015", 1000, debit: true, savings: true));

        // Act
        var file = _writer.Write(request);
        var lines = Lines(file);
        var header = lines.Single(line => line[0] == '5');
        var control = lines.Single(line => line[0] == '8');

        // Assert
        Assert.Equal("225", header[1..4]);
        Assert.Equal(secCode, header[50..53]);
        Assert.Equal(["27", "37"], lines.Where(line => line[0] == '6').Select(line => line[1..3]));
        Assert.Equal("225", control[1..4]);
        Assert.Equal("000000003500", control[20..32]);
        Assert.Equal("000000000000", control[32..44]);
        Assert.Equal(3500, file.TotalDebitCents);
        Assert.Equal(0, file.TotalCreditCents);
    }

    [Fact]
    public void Write_ADebitPrenote_CarriesNoAmount_WithTheDebitTestCode()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 999, prenote: true, debit: true), Person("s", "011000015", 0, prenote: true, savings: true, debit: true));

        // Act
        var lines = Lines(_writer.Write(request));
        var entries = lines.Where(line => line[0] == '6').ToList();

        // Assert
        Assert.Equal(["28", "38"], entries.Select(entry => entry[1..3]));
        Assert.All(entries, entry => Assert.Equal("0000000000", entry[29..39]));
        Assert.Equal("225", lines.Single(line => line[0] == '5')[1..4]);
    }

    [Fact]
    public void Write_ADebitBatchWithAnOffset_CreditsTheOriginatorForTheTotal()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 2500, debit: true), Person("b", "011000015", 1500, debit: true));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            AccountNumber = "555000111",
            AccountType = AchAccountType.Savings,
            Name = "Contoso",
        };

        // Act
        var file = _writer.Write(request);
        var lines = Lines(file);
        var offset = lines.Where(line => line[0] == '6').Last();
        var control = lines.Single(line => line[0] == '8');

        // Assert
        Assert.Equal("32", offset[1..3]);
        Assert.Equal("90000000", offset[3..11]);
        Assert.Equal("0000004000", offset[29..39]);
        Assert.Equal("200", control[1..4]);
        Assert.Equal("000003", control[4..10]);
        Assert.Equal("000000004000", control[20..32]);
        Assert.Equal("000000004000", control[32..44]);
        Assert.Equal("900000000000003", offset[79..94]);
    }

    [Fact]
    public void Write_AMixedBatch_Uses200_AndTheOffsetBalancesTheNet()
    {
        // Arrange: 5,000 of debits and 1,200 of credits; the offset credits the originator 3,800.
        var request = Request(Person("a", "021000021", 5000, debit: true), Person("b", "011000015", 1200));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            AccountNumber = "555000111",
            Name = "Contoso",
        };

        // Act
        var file = _writer.Write(request);
        var offset = Lines(file).Where(line => line[0] == '6').Last();

        // Assert
        Assert.Equal("22", offset[1..3]);
        Assert.Equal("0000003800", offset[29..39]);
        Assert.Equal(AchServiceClassCodes.Mixed, file.File.Batches[0].Header.ServiceClassCode);
        Assert.Equal(5000, file.TotalDebitCents);
        Assert.Equal(5000, file.TotalCreditCents);
    }

    [Fact]
    public void Write_ABatchThatNetsToZero_HasNoOffset()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 700, debit: true), Person("b", "011000015", 700));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            AccountNumber = "555000111",
        };

        // Act
        var file = _writer.Write(request);

        // Assert
        Assert.Equal(2, file.File.Batches[0].Entries.Count);
    }

    [Theory]
    [InlineData(AchServiceClassCodes.CreditsOnly)]
    [InlineData("201")]
    public void Write_AServiceClassThatDoesNotAllowTheEntries_IsRefused(string serviceClassCode)
    {
        // Arrange
        var request = Request(Person("a", "021000021", 700, debit: true));
        request.Batches[0].ServiceClassCode = serviceClassCode;

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
    }

    [Fact]
    public void Write_ABankThatAsksFor200_GetsItForDebitsOnly()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 700, debit: true));
        request.Batches[0].ServiceClassCode = AchServiceClassCodes.Mixed;

        // Act
        var lines = Lines(_writer.Write(request));

        // Assert
        Assert.Equal("200", lines.Single(line => line[0] == '5')[1..4]);
        Assert.Equal("200", lines.Single(line => line[0] == '8')[1..4]);
    }

    [Fact]
    public void Write_AWebDebit_CarriesItsPaymentTypeInTheDiscretionaryData()
    {
        // Arrange
        var request = Request();
        var entry = Person("a", "021000021", 4999, debit: true);
        entry.DiscretionaryData = AchWebPaymentTypes.Recurring;
        request.Batches[0] = Batch(AchSecCodes.Web);
        request.Batches[0].Entries.Add(entry);

        // Act
        var line = Lines(_writer.Write(request)).Single(record => record[0] == '6');

        // Assert
        Assert.Equal("R ", line[76..78]);
    }

    [Fact]
    public void Write_ASameDayBatch_SettlesTheDayTheFileIsMade()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 4999, debit: true));
        request.Batches[0].IsSameDay = true;
        request.Batches[0].EffectiveDate = new DateOnly(2026, 11, 13);
        request.Batches[0].CompanyDescriptiveDate = AchBatchRequest.SameDayDescriptiveDate(new TimeOnly(13, 0));

        // Act
        var header = Lines(_writer.Write(request)).Single(line => line[0] == '5');

        // Assert
        Assert.Equal("SD1300", header[63..69]);
        Assert.Equal("261113", header[69..75]);
    }

    [Fact]
    public void Write_ASameDayBatchForAnotherDay_IsRefused()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 4999, debit: true));
        request.Batches[0].IsSameDay = true;

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
    }

    [Fact]
    public void Write_ASameDayEntryOverTheLimit_IsRefused()
    {
        // Arrange
        var request = Request(Person("a", "021000021", AchFormat.SameDayEntryLimitCents + 1, debit: true));
        request.Batches[0].IsSameDay = true;
        request.Batches[0].EffectiveDate = new DateOnly(2026, 11, 13);

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
    }

    [Fact]
    public void Write_PaymentRelatedInformation_AddsAnAddendaTheControlsCount()
    {
        // Arrange
        var entry = Person("a", "021000021", 4999, debit: true);
        entry.PaymentRelatedInformation = "Invoice INV-00042";
        var request = Request(entry, Person("b", "011000015", 100, debit: true));

        // Act
        var file = _writer.Write(request);
        var lines = Lines(file);
        var detail = lines.First(line => line[0] == '6');
        var addenda = lines.Single(line => line[0] == '7');

        // Assert
        Assert.Equal('1', detail[78]);
        Assert.Equal("705", addenda[..3]);
        Assert.Equal("INVOICE INV-00042".PadRight(80), addenda[3..83]);
        Assert.Equal("0001", addenda[83..87]);
        Assert.Equal(detail[87..94], addenda[87..94]);
        Assert.Equal("000003", lines.Single(line => line[0] == '8')[4..10]);
        Assert.Equal("00000003", lines.Single(line => line[0] == '9' && line[1] != '9')[13..21]);
    }

    [Fact]
    public void Write_ATaxPaymentAddenda_KeepsItsSeparators()
    {
        // Arrange: the record a CCD+ tax payment carries.
        var entry = Person("a", "021000021", 4999);
        entry.PaymentRelatedInformation = "TXP*123456789*94105*261231*T*0000004999*****\\";

        // Act
        var addenda = Lines(_writer.Write(Request(entry))).Single(line => line[0] == '7');

        // Assert
        Assert.Equal(entry.PaymentRelatedInformation.PadRight(80), addenda[3..83]);
    }

    [Fact]
    public void Write_AnAddendaWithLineBreaksOrOtherAlphabets_StaysOnOneLineOfAscii()
    {
        // Arrange
        var entry = Person("a", "021000021", 4999);
        entry.PaymentRelatedInformation = "RMR*Caf\u00e9\r\n9\u0085\u2028\u20ac\u0000~";

        // Act
        var file = _writer.Write(Request(entry));
        var addenda = Lines(file).Single(line => line[0] == '7');

        // Assert
        Assert.Equal("RMR*CAFE  9    ~".PadRight(80), addenda[3..83]);
        Assert.All(Lines(file), line => Assert.Equal(AchFormat.RecordLength, line.Length));
        Assert.All(file.Text.Replace(AchFormat.LineBreak, string.Empty, StringComparison.Ordinal), character => Assert.InRange(character, ' ', '~'));
    }

    [Fact]
    public void Write_TheEntryHash_KeepsItsLastTenDigits()
    {
        // Arrange: 2,000 entries to 99999999 hash to 199,999,998,000, which keeps 9,999,998,000.
        var request = Request([.. Enumerable.Range(1, 2000).Select(index => Person("e" + index, "999999995", 1, debit: true))]);

        // Act
        var file = _writer.Write(request);
        var control = Lines(file).Single(line => line[0] == '8');

        // Assert
        Assert.Equal("9999998000", control[10..20]);
        Assert.Equal(9_999_998_000, file.File.Control.EntryHash);
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(5, 10)]
    [InlineData(6, 10)]
    [InlineData(7, 20)]
    [InlineData(16, 20)]
    [InlineData(17, 30)]
    public void Write_FillsTheLastBlockWithLinesOfNines(int entries, int expectedLines)
    {
        // Arrange: a header, a batch header, the entries, a batch control and a file control.
        var request = Request([.. Enumerable.Range(1, entries).Select(index => Person("e" + index, "021000021", 100, debit: true))]);
        var records = entries + 4;

        // Act
        var file = _writer.Write(request);
        var lines = Lines(file);

        // Assert
        Assert.Equal(expectedLines, lines.Count);
        Assert.All(lines, line => Assert.Equal(AchFormat.RecordLength, line.Length));
        Assert.All(lines.Skip(records), line => Assert.Equal(new string('9', AchFormat.RecordLength), line));
        Assert.Equal(expectedLines / 10, file.File.Control.BlockCount);
        Assert.EndsWith(AchFormat.LineBreak, file.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_ATraceSeriesPastItsEnd_StartsOverAtOne()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 100, debit: true), Person("b", "021000021", 100, debit: true));
        request.TraceSequences = [AchTraceNumbers.MaxSequence, AchTraceNumbers.MaxSequence + 1];

        // Act
        var file = _writer.Write(request);

        // Assert
        Assert.Equal("900000009999999", file.TraceNumbers["a"]);
        Assert.Equal("900000000000001", file.TraceNumbers["b"]);
    }

    [Fact]
    public void Write_FewerTraceSequencesThanEntries_IsRefused_NotNumberedByPosition()
    {
        // Arrange: the third entry, the offset, has no number of the series; numbered by its position it would repeat
        // the trace number of an earlier file.
        var request = Request(Person("a", "021000021", 100, debit: true), Person("b", "021000021", 100, debit: true));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            AccountNumber = "555000111",
        };
        request.TraceSequences = [501, 502];

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
        request.TraceSequences.Add(503);
        Assert.Equal(["900000000000501", "900000000000502", "900000000000503"], _writer.Write(request).File.Batches[0].Entries.Select(entry => entry.TraceNumber));
    }

    [Fact]
    public void SeriesOf_KeepsTheNameSitesAlreadyNumberUnder()
    {
        // Act + Assert
        Assert.Equal("Disbursements:Trace:02100002", AchTraceNumbers.SeriesOf("02100002"));
        Assert.Throws<ArgumentException>(() => AchTraceNumbers.SeriesOf("021000021"));
    }

    [Theory]
    [InlineData(501)]
    [InlineData(501 + AchTraceNumbers.MaxSequence)]
    public void Write_ATraceNumberUsedTwiceInAFile_IsRefused(long repeated)
    {
        // Arrange: the second batch's entry gets the first one's number, as given or once its sequence starts over.
        var request = Request(Person("a", "021000021", 100, debit: true));
        var second = Batch(AchSecCodes.Ccd);
        second.Entries.Add(Person("b", "011000015", 200, debit: true));
        request.Batches.Add(second);
        request.TraceSequences = [501, repeated];

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
    }

    [Fact]
    public void Write_AnOffsetWithTheTraceNumberOfAnEntry_IsRefused()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 100));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            AccountNumber = "555000111",
            Name = "Contoso",
        };
        request.TraceSequences = [501, 501];

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
    }

    [Fact]
    public void Write_OneSequenceForTwoOriginatingBanks_IsWritten()
    {
        // Arrange: each bank has its own series, so both may be at the same number.
        var request = Request(Person("a", "021000021", 100, debit: true));
        var second = Batch(AchSecCodes.Ccd);
        second.OriginatingDfi = "80000000";
        second.Entries.Add(Person("b", "011000015", 200, debit: true));
        request.Batches.Add(second);
        request.TraceSequences = [501, 501];

        // Act
        var file = _writer.Write(request);

        // Assert
        Assert.Equal("900000000000501", file.TraceNumbers["a"]);
        Assert.Equal("800000000000501", file.TraceNumbers["b"]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Write_ATraceSequenceBelowOne_IsRefused(long sequence)
    {
        // Arrange
        var request = Request(Person("a", "021000021", 100, debit: true));
        request.TraceSequences = [sequence];

        // Act + Assert
        Assert.ThrowsAny<ArgumentException>(() => _writer.Write(request));
    }

    [Fact]
    public void Write_AKeyUsedTwice_IsRefused()
    {
        // Arrange: a return is matched by the trace number of the entry's key, so one key can't name two entries.
        var request = Request(Person("a", "021000021", 100, debit: true));
        var second = Batch(AchSecCodes.Ccd);
        second.Entries.Add(Person("a", "011000015", 200, debit: true));
        request.Batches.Add(second);

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
    }

    [Fact]
    public void Write_ABatchWithoutEntries_IsRefused()
        => Assert.Throws<ArgumentException>(() => _writer.Write(Request()));

    [Fact]
    public void Write_TheFileControl_AddsTheBatches_AndKeepsTheLastTenDigitsOfTheHash()
    {
        // Arrange: each batch hashes to 101 x 99,999,999 = 10,099,999,899, which keeps 99,999,899; the file to twice that.
        var request = Request([.. Enumerable.Range(1, 101).Select(index => Person("p" + index, "999999995", 100, debit: true))]);
        var second = Batch(AchSecCodes.Ccd);

        foreach (var index in Enumerable.Range(1, 101))
        {
            second.Entries.Add(Person("c" + index, "999999995", 200, debit: true));
        }

        request.Batches.Add(second);

        // Act
        var lines = Lines(_writer.Write(request));
        var controls = lines.Where(line => line[0] == '8').ToList();
        var fileControl = lines.Single(line => line[0] == '9' && line[1] != '9');

        // Assert: 208 records fill 21 blocks.
        Assert.All(controls, control => Assert.Equal("0099999899", control[10..20]));
        Assert.All(controls, control => Assert.Equal("225", control[1..4]));
        Assert.Equal("000002", fileControl[1..7]);
        Assert.Equal("000021", fileControl[7..13]);
        Assert.Equal("00000202", fileControl[13..21]);
        Assert.Equal("0199999798", fileControl[21..31]);
        Assert.Equal("000000030300", fileControl[31..43]);
        Assert.Equal("000000000000", fileControl[43..55]);
        Assert.Equal(210, lines.Count);
    }

    [Fact]
    public void Write_AnUnsupportedClass_IsRefused()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 100, debit: true));
        request.Batches[0].SecCode = "TEL";

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
    }
}
