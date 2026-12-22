using System.Globalization;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.Ach;

/// <summary>
/// A file of credits checked record by record: lengths, blocking, hashes, totals and trace numbers; and the return and
/// change file read back. These are the bank file tests Direct Deposit had before its Nacha code moved to the ACH library.
/// </summary>
public sealed class AchCreditFileTests
{
    private static readonly AchFileWriter _writer = new();
    private static readonly AchFileReader _reader = new();

    [Fact]
    public void Write_EveryRecordIs94Characters_InBlocksOfTen()
    {
        // Act
        var file = _writer.Write(Request(Person("a", "021000021", 125050), Person("b", "011000015", 50000)));
        var lines = Lines(file);

        // Assert
        Assert.All(lines, line => Assert.Equal(94, line.Length));
        Assert.Equal(0, lines.Count % 10);
        Assert.Equal('1', lines[0][0]);
        Assert.Equal(new string('9', 94), lines[^1]);
    }

    [Fact]
    public void Write_TheFileHeader_HoldsTheDestinationOriginDateAndModifier()
    {
        // Act
        var header = Lines(_writer.Write(Request(Person("a", "021000021", 100))))[0];

        // Assert
        Assert.Equal("101", header[..3]);
        Assert.Equal(" 900000001", header[3..13]);
        Assert.Equal("1123456789", header[13..23]);
        Assert.Equal("261113", header[23..29]);
        Assert.Equal("1530", header[29..33]);
        Assert.Equal('B', header[33]);
        Assert.Equal("094101", header[34..40]);
        Assert.Equal("FIRST BANK".PadRight(23), header[40..63]);
        Assert.Equal("CONTOSO LTD".PadRight(23), header[63..86]);
    }

    [Fact]
    public void Write_AnEntry_HoldsTheCodeRoutingAccountAmountNameAndTrace()
    {
        // Act
        var file = _writer.Write(Request(Person("a", "021000021", 125050, name: "Zoë Ann-Marie O'Neil")));
        var entry = Lines(file).Single(line => line[0] == '6');

        // Assert
        Assert.Equal("22", entry[1..3]);
        Assert.Equal("02100002", entry[3..11]);
        Assert.Equal('1', entry[11]);
        Assert.Equal("123456789".PadRight(17), entry[12..29]);
        Assert.Equal("0000125050", entry[29..39]);
        Assert.Equal("ZOE ANN-MARIE O'NEIL".PadRight(22), entry[54..76]);
        Assert.Equal('0', entry[78]);
        Assert.Equal("900000000000001", entry[79..94]);
        Assert.Equal("900000000000001", file.TraceNumbers["a"]);
    }

    [Fact]
    public void Write_TheBatchAndFileControls_CountHashAndTotalTheEntries()
    {
        // Act
        var file = _writer.Write(Request(Person("a", "021000021", 125050), Person("b", "011000015", 50000)));
        var lines = Lines(file);
        var batchControl = lines.Single(line => line[0] == '8');
        var fileControl = lines.Single(line => line[0] == '9' && line != new string('9', 94));

        // Assert: 02100002 + 01100001 = 03200003.
        Assert.Equal("220", batchControl[1..4]);
        Assert.Equal("000002", batchControl[4..10]);
        Assert.Equal("0003200003", batchControl[10..20]);
        Assert.Equal("000000000000", batchControl[20..32]);
        Assert.Equal("000000175050", batchControl[32..44]);
        Assert.Equal("000001", fileControl[1..7]);
        Assert.Equal("000001", fileControl[7..13]);
        Assert.Equal("00000002", fileControl[13..21]);
        Assert.Equal("0003200003", fileControl[21..31]);
        Assert.Equal("000000175050", fileControl[43..55]);
        Assert.Equal(175050, file.TotalCreditCents);
    }

    [Fact]
    public void Write_PeopleAndBusinesses_GoInSeparatePpdAndCcdBatches()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 100));
        var business = Batch(AchSecCodes.Ccd);

        business.Entries.Add(Person("b", "011000015", 200));
        request.Batches.Add(business);

        // Act
        var file = _writer.Write(request);
        var headers = Lines(file).Where(line => line[0] == '5').ToList();

        // Assert
        Assert.Equal(["PPD", "CCD"], headers.Select(header => header[50..53]));
        Assert.Equal(["0000001", "0000002"], headers.Select(header => header[87..94]));
        Assert.Equal("PAYROLL   ", headers[0][53..63]);
        Assert.Equal("261116", headers[0][69..75]);
        Assert.Equal("90000000", headers[0][79..87]);
    }

    [Fact]
    public void Write_APrenote_CarriesNoAmount_WithTheTestCode()
    {
        // Act
        var file = _writer.Write(Request(Person("a", "021000021", 999, prenote: true), Person("s", "011000015", 0, prenote: true, savings: true)));
        var entries = Lines(file).Where(line => line[0] == '6').ToList();

        // Assert
        Assert.Equal(["23", "33"], entries.Select(entry => entry[1..3]));
        Assert.All(entries, entry => Assert.Equal("0000000000", entry[29..39]));
    }

    [Fact]
    public void Write_WithAnOffset_DebitsTheBusinessAccountForTheTotal()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 125050));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            AccountNumber = "555000111",
            Name = "Contoso",
        };

        // Act
        var lines = Lines(_writer.Write(request));
        var offset = lines.Where(line => line[0] == '6').Last();
        var control = lines.Single(line => line[0] == '8');

        // Assert
        Assert.Equal("27", offset[1..3]);
        Assert.Equal("555000111".PadRight(17), offset[12..29]);
        Assert.Equal("0000125050", offset[29..39]);
        Assert.Equal("200", control[1..4]);
        Assert.Equal("000002", control[4..10]);
        Assert.Equal("000000125050", control[20..32]);
        Assert.Equal("000000125050", control[32..44]);
    }

    [Fact]
    public void Write_ARoutingNumberThatIsNotNineDigits_IsRefused()
        => Assert.Throws<ArgumentException>(() => _writer.Write(Request(Person("a", "12345", 100))));

    [Fact]
    public void Write_AnAccountNumberOver17Characters_IsRefused_NotCut()
    {
        // Arrange
        var entry = Person("long", "021000021", 100);
        entry.AccountNumber = "123456789012345678";

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(Request(entry)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("***")]
    public void Write_ABlankAccountNumber_IsRefused(string accountNumber)
    {
        // Arrange
        var entry = Person("blank", "021000021", 100);
        entry.AccountNumber = accountNumber;

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(Request(entry)));
    }

    [Theory]
    [InlineData("123456789012345678")]
    [InlineData(" ")]
    [InlineData("***")]
    public void Write_AnOffsetAccountNumberThatIsTooLongOrBlank_IsRefused_NotCut(string accountNumber)
    {
        // Arrange
        var request = Request(Person("a", "021000021", 100));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            AccountNumber = accountNumber,
            Name = "Contoso",
        };

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
    }

    [Fact]
    public void Write_ABatchThatNeedsNoOffsetEntry_DoesNotCheckTheOffsetAccount()
    {
        // Arrange: test entries carry no money, so nothing is written for the offset.
        var request = Request(Person("a", "021000021", 0, prenote: true));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            Name = "Contoso",
        };

        // Act
        var file = _writer.Write(request);

        // Assert
        Assert.Single(file.File.Batches[0].Entries);
    }

    [Fact]
    public void Write_AnOffsetAccountNumberOf17CharactersWithSpaces_IsWrittenWhole()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 100));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            AccountNumber = "1234 5678 9012 34567",
            Name = "Contoso",
        };

        // Act
        var file = _writer.Write(request);

        // Assert
        Assert.Equal("12345678901234567", file.File.Batches[0].Entries[^1].AccountNumber);
    }

    [Fact]
    public void Write_WithoutAnEntryDescription_IsRefused()
    {
        // Arrange
        var request = Request(Person("a", "021000021", 100));
        request.Batches[0].CompanyEntryDescription = " ";

        // Act + Assert
        Assert.Throws<ArgumentException>(() => _writer.Write(request));
    }

    [Theory]
    [InlineData(0, 'A')]
    [InlineData(1, 'B')]
    [InlineData(25, 'Z')]
    [InlineData(26, '0')]
    [InlineData(99, '9')]
    public void FileIdModifier_LettersTheFilesOfADay(int filesAlreadyToday, char expected)
        => Assert.Equal(expected, AchFormat.FileIdModifier(filesAlreadyToday));

    [Fact]
    public void ReadReturns_ReadsReturnsAndNoticesOfChange()
    {
        // Arrange: a return of trace 900000000000001 (R03) and a notice of change C01 for 900000000000002.
        var text = ReturnFileOf(
            Pad("621021000021123456789        00001250500000000000     PAT DOE                1900000000000001"),
            Pad("799R03900000000000001      02100002                                            021000020000001"),
            Pad("621021000021555           00000000000000000000     LEE DOE                1900000000000002"),
            Pad("798C01900000000000002      02100002987654321                                  021000020000002"));

        // Act
        var file = _reader.ReadReturns(text);

        // Assert
        Assert.Empty(file.Problems);
        var returned = Assert.Single(file.Returns);
        Assert.Equal("900000000000001", returned.OriginalTraceNumber);
        Assert.Equal("R03", returned.ReturnCode);
        Assert.Equal(AchReturnKind.Return, returned.Kind);
        Assert.Equal("02100002", returned.OriginalReceivingDfi);
        Assert.Equal(125050, returned.Entry.AmountCents);
        Assert.Contains("can't be found", AchReturnCodes.Describe(returned.ReturnCode, RecipeRoundTrip.Localizer<AchCreditFileTests>()).Value, StringComparison.Ordinal);
        var notice = Assert.Single(file.Notices);
        Assert.Equal("C01", notice.ChangeCode);
        Assert.Equal("900000000000002", notice.OriginalTraceNumber);
        Assert.Equal("987654321", notice.Correction.AccountNumber);
        Assert.Equal("987654321", _reader.ReadCorrection(notice.ChangeCode, notice.CorrectedData).AccountNumber);
    }

    [Theory]
    [InlineData("C01", "987654321", null, "987654321", null)]
    [InlineData("C02", "011000015", "011000015", null, null)]
    [InlineData("C03", "011000015   987654321", "011000015", "987654321", null)]
    [InlineData("C05", "32", null, null, AchAccountType.Savings)]
    [InlineData("C06", "987654321           32", null, "987654321", AchAccountType.Savings)]
    [InlineData("C07", "011000015987654321        22", "011000015", "987654321", AchAccountType.Checking)]
    public void ReadCorrection_ReadsEachKindOfAccountNotice(string code, string data, string routing, string account, AchAccountType? accountType)
    {
        // Act
        var correction = _reader.ReadCorrection(code, data);

        // Assert
        Assert.Equal(routing, correction.RoutingNumber);
        Assert.Equal(account, correction.AccountNumber);
        Assert.Equal(accountType, correction.AccountType);
        Assert.True(correction.ChangesAccount);
    }

    [Fact]
    public void ReadCorrection_AnUnknownCode_IsNotApplied()
        => Assert.Null(_reader.ReadCorrection("C99", "anything"));

    internal static AchFileRequest Request(params AchEntryRequest[] entries)
    {
        var batch = Batch(AchSecCodes.Ppd);

        foreach (var entry in entries)
        {
            batch.Entries.Add(entry);
        }

        return new AchFileRequest
        {
            ImmediateDestination = "900000001",
            ImmediateDestinationName = "First Bank",
            ImmediateOrigin = "1123456789",
            ImmediateOriginName = "Contoso Ltd",
            CreatedLocal = new DateTime(2026, 11, 13, 15, 30, 0),
            FileIdModifier = 'B',
            Batches = [batch],
        };
    }

    internal static AchBatchRequest Batch(string secCode)
        => new()
        {
            SecCode = secCode,
            CompanyName = "Contoso Ltd",
            CompanyIdentification = "1123456789",
            CompanyEntryDescription = "PAYROLL",
            EffectiveDate = new DateOnly(2026, 11, 16),
            OriginatingDfi = "90000000",
        };

    internal static AchEntryRequest Person(string key, string routing, long cents, bool prenote = false, bool savings = false, string name = "Pat Doe", bool debit = false)
        => new()
        {
            Key = key,
            RoutingNumber = routing,
            AccountNumber = "123456789",
            AmountCents = cents,
            IsDebit = debit,
            IsPrenote = prenote,
            AccountType = savings ? AchAccountType.Savings : AchAccountType.Checking,
            IndividualId = "staff-" + key,
            Name = name,
        };

    // A bank return file with one return of the entry with the given trace number.
    internal static string ReturnFile(string traceNumber, string code)
        => ReturnFileOf(
            Pad("621021000021123456789        00001250500000000000     PAT DOE                1" + traceNumber),
            Pad("799" + code + traceNumber + "      02100002                                            021000020000001"));

    // A complete bank return file around the given entry and addenda records: file and batch headers, the controls that
    // count, hash and total the records, and the lines of nines that fill the block.
    internal static string ReturnFileOf(params string[] records)
    {
        var entries = records.Where(record => record[0] == '6').ToList();
        var count = records.Length.ToString(CultureInfo.InvariantCulture);
        var hash = entries.Sum(entry => long.Parse(entry[3..11], CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture).PadLeft(10, '0');
        var totals = Total(entries, "26", "27", "36", "37") + Total(entries, "21", "22", "31", "32");
        var lines = new List<string>
        {
            Pad("101 900000001 112345678926111315300A094101FIRST BANK"),
            "5200" + "FIRST BANK".PadRight(36) + "1123456789" + "PPD" + "RETURN".PadRight(16) + "261117" + "   " + "1" + "02100002" + "0000001",
        };

        lines.AddRange(records);
        lines.Add("8200" + count.PadLeft(6, '0') + hash + totals + "1123456789" + new string(' ', 25) + "02100002" + "0000001");

        var blocks = (lines.Count + 10) / 10;

        lines.Add(Pad("9000001" + blocks.ToString(CultureInfo.InvariantCulture).PadLeft(6, '0') + count.PadLeft(8, '0') + hash + totals));

        while (lines.Count % 10 != 0)
        {
            lines.Add(new string('9', 94));
        }

        return string.Join("\r\n", lines) + "\r\n";
    }

    private static string Total(List<string> entries, params string[] transactionCodes)
        => entries.Where(entry => transactionCodes.Contains(entry[1..3])).Sum(entry => long.Parse(entry[29..39], CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture).PadLeft(12, '0');

    internal static List<string> Lines(AchFileResult file)
        => file.Text.Split(AchFormat.LineBreak, StringSplitOptions.RemoveEmptyEntries).ToList();

    internal static string Pad(string record)
        => record.PadRight(94);
}
