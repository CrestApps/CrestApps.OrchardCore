using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Tests.Doubles;

using static CrestApps.OrchardCore.Tests.Ach.AchCreditFileTests;

namespace CrestApps.OrchardCore.Tests.Ach;

/// <summary>
/// Files read back: a written file round-trips through its records, broken controls are reported, and a bank's return
/// file gives returns of every layout (plain, dishonored, contested) and notifications of change C01 to C13.
/// </summary>
public sealed class AchFileReaderTests
{
    private static readonly AchFileWriter _writer = new();
    private static readonly AchFileReader _reader = new();

    [Fact]
    public void Read_AWrittenFile_RoundTripsThroughItsRecords()
    {
        // Arrange: a PPD batch of credits with an offset, and a WEB batch of debits with an addenda.
        var request = Request(Person("a", "021000021", 125050), Person("b", "011000015", 50000, savings: true));
        request.Batches[0].Offset = new AchOffsetRequest
        {
            RoutingNumber = "900000001",
            AccountNumber = "555000111",
            Name = "Contoso",
        };

        var web = Batch(AchSecCodes.Web);
        var debit = Person("c", "021000021", 4999, debit: true);
        debit.DiscretionaryData = AchWebPaymentTypes.Single;
        debit.PaymentRelatedInformation = "INV-00042";
        web.Entries.Add(debit);
        request.Batches.Add(web);
        var written = _writer.Write(request);

        // Act
        var read = _reader.Read(written.Text);

        // Assert
        Assert.Empty(read.Problems);
        Assert.Equal(written.Text, _writer.Format(read.File));
        Assert.Equal(2, read.File.Batches.Count);
        Assert.Equal("WEB", read.File.Batches[1].Header.SecCode);
        Assert.Equal(new DateOnly(2026, 11, 16), read.File.Batches[0].Header.EffectiveDate);
        Assert.Equal("021000021", read.File.Batches[0].Entries[0].RoutingNumber);
        Assert.Equal("INV-00042", Assert.Single(read.File.Batches[1].Entries[0].Addenda).PaymentRelatedInformation);
        Assert.Equal(written.TraceNumbers["c"], read.File.Batches[1].Entries[0].TraceNumber);
        Assert.Equal(new TimeOnly(15, 30), read.File.Header.CreationTime);
        Assert.Equal('B', read.File.Header.FileIdModifier);
    }

    [Fact]
    public void Read_AFileWithoutLineBreaks_IsCutIntoRecords()
    {
        // Arrange
        var written = _writer.Write(Request(Person("a", "021000021", 100)));
        var text = written.Text.Replace(AchFormat.LineBreak, string.Empty, StringComparison.Ordinal);

        // Act
        var read = _reader.Read(text);

        // Assert
        Assert.Empty(read.Problems);
        Assert.Equal(written.Text, _writer.Format(read.File));
    }

    [Fact]
    public void Read_ReportsControlsThatDoNotMatchTheEntries()
    {
        // Arrange: the batch control's credit total changed from 100 to 999.
        var lines = Lines(_writer.Write(Request(Person("a", "021000021", 100))));
        var control = lines.FindIndex(line => line[0] == '8');
        lines[control] = lines[control][..32] + "000000000999" + lines[control][44..];

        // Act
        var read = _reader.Read(string.Join("\r\n", lines));

        // Assert
        Assert.Contains(read.Problems, problem => problem.Contains("totals of batch 1", StringComparison.Ordinal));
        Assert.Contains(read.Problems, problem => problem.Contains("file control's totals", StringComparison.Ordinal));
    }

    [Fact]
    public void Read_ReportsShortRecordsAndAMissingControl()
    {
        // Act
        var read = _reader.Read(Pad("101 900000001 112345678926111315300A094101FIRST BANK") + "\r\nshort");

        // Assert
        Assert.Contains("Line 2 is 5 characters instead of 94.", read.Problems);
        Assert.Contains("The file has no file control record.", read.Problems);
    }

    [Fact]
    public void ReadReturns_AReturnOfADeceasedReceiver_GivesTheDateOfDeath()
    {
        // Arrange
        var record = "799R15900000000000001" + "261101" + "02100002" + "DECEASED".PadRight(44) + "021000020000001";

        // Act
        var file = _reader.ReadReturns(record);

        // Assert
        var returned = Assert.Single(file.Returns);
        Assert.Equal("R15", returned.ReturnCode);
        Assert.Equal(new DateOnly(2026, 11, 1), returned.DateOfDeath);
        Assert.Equal("DECEASED", returned.AddendaInformation);
        Assert.Equal("02100002", returned.OriginalReceivingDfi);
        Assert.Equal("021000020000001", returned.AddendaTraceNumber);
        Assert.Null(returned.Entry);
    }

    [Fact]
    public void ReadReturns_ADishonoredReturn_GivesTheReturnItAnswers()
    {
        // Arrange: R69 dishonors the R01 return with trace 021000020000777.
        var record = "799R69900000000000001" + "      " + "02100002" + "   " + "021000020000777" + "330" + "01" + "FIELD ERROR".PadRight(21) + "900000010000009";

        // Act
        var file = _reader.ReadReturns(record);

        // Assert
        var returned = Assert.Single(file.Returns);
        Assert.Equal(AchReturnKind.Dishonored, returned.Kind);
        Assert.Equal("900000000000001", returned.OriginalTraceNumber);
        Assert.Equal("021000020000777", returned.ReturnTraceNumber);
        Assert.Equal("R01", returned.OriginalReturnCode);
        Assert.Equal("FIELD ERROR", returned.AddendaInformation);
        Assert.Equal("900000010000009", returned.AddendaTraceNumber);
    }

    [Fact]
    public void ReadReturns_AContestedDishonoredReturn_GivesBothReturnsItAnswers()
    {
        // Arrange: R73 contests the R69 dishonor (trace 900000010000009) of the R01 return (trace 021000020000777).
        var record = "799R73900000000000001" + "261105" + "02100002" + "330" + "021000020000777" + "330" + "01" + "900000010000009" + "330" + "69" + " " + "021000020000003";

        // Act
        var file = _reader.ReadReturns(record);

        // Assert
        var returned = Assert.Single(file.Returns);
        Assert.Equal(94, record.Length);
        Assert.Equal(AchReturnKind.Contested, returned.Kind);
        Assert.Equal("021000020000777", returned.ReturnTraceNumber);
        Assert.Equal("R01", returned.OriginalReturnCode);
        Assert.Equal("900000010000009", returned.DishonoredReturnTraceNumber);
        Assert.Equal("R69", returned.DishonoredReturnCode);
    }

    [Theory]
    [InlineData("R61", AchReturnKind.Dishonored)]
    [InlineData("R62", AchReturnKind.Dishonored)]
    [InlineData("R67", AchReturnKind.Dishonored)]
    [InlineData("R68", AchReturnKind.Dishonored)]
    [InlineData("R70", AchReturnKind.Dishonored)]
    [InlineData("R71", AchReturnKind.Contested)]
    [InlineData("R77", AchReturnKind.Contested)]
    [InlineData("R80", AchReturnKind.Return)]
    [InlineData("R85", AchReturnKind.Return)]
    public void ReadReturns_ReadsTheKindOfEveryLaterCode(string code, AchReturnKind kind)
    {
        // Act
        var file = _reader.ReadReturns(ReturnFile("900000000000001", code));

        // Assert
        var returned = Assert.Single(file.Returns);
        Assert.Equal(code, returned.ReturnCode);
        Assert.Equal(kind, returned.Kind);
        Assert.Equal("900000000000001", returned.OriginalTraceNumber);
        Assert.Equal(125050, returned.Entry.AmountCents);
    }

    [Fact]
    public void ReadReturns_AShortAddenda_IsAProblem()
    {
        // Act
        var file = _reader.ReadReturns("799R01900000000000001");

        // Assert
        Assert.Equal(["Line 1 is shorter than an addenda record."], file.Problems);
        Assert.Empty(file.Returns);
    }

    [Theory]
    [InlineData("C04", "JANE DOE")]
    [InlineData("C08", "DE89370400440532013000")]
    [InlineData("C09", "EMP-0042")]
    [InlineData("C10", "CONTOSO LLC")]
    [InlineData("C11", "1987654321")]
    public void ReadCorrection_ReadsTheNoticesThatDoNotChangeTheAccount(string code, string value)
    {
        // Act
        var correction = _reader.ReadCorrection(code, value);

        // Assert
        Assert.False(correction.ChangesAccount);
        Assert.Contains(value, new[] { correction.IndividualName, correction.ReceivingDfiIdentification, correction.IndividualId, correction.CompanyName, correction.CompanyIdentification });
    }

    [Fact]
    public void ReadCorrection_C12_GivesTheCompanyNameAndIdentification()
    {
        // Act
        var correction = _reader.ReadCorrection("C12", "CONTOSO LLC     1987654321");

        // Assert
        Assert.Equal("CONTOSO LLC", correction.CompanyName);
        Assert.Equal("1987654321", correction.CompanyIdentification);
    }

    [Fact]
    public void ReadCorrection_C13_IsKnown_ButCorrectsNothing()
    {
        // Act
        var correction = _reader.ReadCorrection("C13", null);

        // Assert
        Assert.NotNull(correction);
        Assert.False(correction.ChangesAccount);
    }

    [Fact]
    public void ReadCorrection_AnUnknownTransactionCode_DoesNotChangeTheKind()
    {
        // Act
        var correction = _reader.ReadCorrection("C05", "99");

        // Assert
        Assert.Equal("99", correction.TransactionCode);
        Assert.Null(correction.AccountType);
        Assert.False(correction.ChangesAccount);
    }

    [Fact]
    public void Codes_CoverR01ToR85AndC01ToC13_EachDescribed()
    {
        // Arrange
        var localizer = RecipeRoundTrip.Localizer<AchFileReaderTests>();

        // Act + Assert
        Assert.Equal(70, AchReturnCodes.All.Count);
        Assert.Equal("R01", AchReturnCodes.All[0]);
        Assert.Equal("R85", AchReturnCodes.All[^1]);
        Assert.All(AchReturnCodes.All, code => Assert.NotNull(AchReturnCodes.Describe(code, localizer)));
        Assert.All(AchChangeCodes.All, code => Assert.NotNull(AchChangeCodes.Describe(code, localizer)));
        Assert.Null(AchReturnCodes.Describe("R48", localizer));
        Assert.Equal(13, AchChangeCodes.All.Count);
    }
}
