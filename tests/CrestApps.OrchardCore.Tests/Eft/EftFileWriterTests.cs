using CrestApps.OrchardCore.Eft;
using CrestApps.OrchardCore.Eft.Models;
using CrestApps.OrchardCore.Eft.Services;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.Eft;

/// <summary>
/// The Canadian bank file, position by position as Payments Canada's Standard 005 lays it out.
/// </summary>
public sealed class EftFileWriterTests
{
    private readonly EftFileWriter _writer = new(RecipeRoundTrip.Localizer<EftFileWriter>());

    [Fact]
    public void Write_TheStandardsSamplePayment_MatchesEveryPosition()
    {
        // Arrange
        var request = Request(new EftPayment
        {
            TransactionCode = EftTransactionCodes.Payroll,
            Amount = 300m,
            FundsDate = new DateOnly(2023, 10, 1),
            InstitutionNumber = "061400152",
            AccountNumber = "4004777777",
            Name = "Tim Jones",
            CrossReference = "AR0545",
            Sundry = "07734567ACJ234H",
        });

        // Act
        var file = _writer.Write(request);

        // Assert
        Assert.True(file.Succeeded);
        var records = Records(file);
        Assert.Equal(3, records.Length);
        Assert.Equal(("A000000001" + "TWCMS10201" + "0042" + "023273" + "00610" + new string(' ', 20) + "CAD").PadRight(1464), records[0]);
        Assert.Equal(
            ("C000000002" + "TWCMS10201" + "0042"
                + "200" + "0000030000" + "023274" + "061400152" + "4004777777  " + new string('0', 25)
                + "CANADIANCO     " + "Tim Jones                     " + "CANADIAN COMPUTER COMPANY     "
                + "TWCMS10201" + "AR0545             " + "000410202" + "01111122222 " + "07734567ACJ234H"
                + new string(' ', 24) + new string('0', 11)).PadRight(1464),
            records[1]);
        Assert.Equal(
            ("Z000000003" + "TWCMS10201" + "0042"
                + "00000000000000" + "00000000" + "00000000030000" + "00000001" + new string('0', 44)).PadRight(1464),
            records[2]);
    }

    [Fact]
    public void Write_SevenCreditsAndADebit_FillsRecordsOfSixAndTotalsEachDirection()
    {
        // Arrange
        var payments = Enumerable.Range(1, 7).Select(i => Payment(amount: i + 0.01m)).ToList();
        payments.Insert(3, Payment(amount: 50m, direction: EftDirection.Debit));

        // Act
        var file = _writer.Write(Request([.. payments]));

        // Assert
        var records = Records(file);
        Assert.Equal("ACCDZ", string.Concat(records.Select(record => record[0])));
        Assert.All(records, record => Assert.Equal(1464, record.Length));
        Assert.Equal(["000000001", "000000002", "000000003", "000000004", "000000005"], records.Select(record => record.Substring(1, 9)));
        Assert.Equal((28.07m, 50m), (file.CreditTotal, file.DebitTotal));
        Assert.Equal("00000000005000" + "00000001" + "00000000002807" + "00000007", records[4].Substring(24, 44));
    }

    [Fact]
    public void Write_AccentsAndLongNames_FitTheFile()
    {
        // Arrange
        var payment = Payment(name: "Ren\u00e9e C\u00f4t\u00e9\u2013L\u2019Heureux de la Montagne-Tremblante");

        // Act
        var file = _writer.Write(Request(payment));

        // Assert
        Assert.Equal("Renee Cote-L'Heureux de la Mon", Records(file)[1].Substring(24 + 80, 30));
    }

    [Theory]
    [InlineData("amount")]
    [InlineData("cents")]
    [InlineData("large")]
    [InlineData("code")]
    [InlineData("institution")]
    [InlineData("account")]
    [InlineData("name")]
    [InlineData("old")]
    [InlineData("number")]
    [InlineData("centre")]
    [InlineData("currency")]
    [InlineData("empty")]
    public void Write_WhatABankWouldRefuse_IsRefusedWithoutAFile(string wrong)
    {
        // Arrange
        var payment = Payment();
        var request = Request(payment);

        switch (wrong)
        {
            case "amount":
                payment.Amount = 0;
                break;
            case "cents":
                payment.Amount = 1.005m;
                break;
            case "large":
                payment.Amount = 100_000_000m;
                break;
            case "code":
                payment.TransactionCode = "20";
                break;
            case "institution":
                payment.InstitutionNumber = "121000248";
                break;
            case "account":
                payment.AccountNumber = "1234567890123";
                break;
            case "name":
                payment.Name = "\u0391\u03bb\u03ad\u03be\u03b7\u03c2";
                break;
            case "old":
                payment.FundsDate = request.CreationDate.AddDays(-31);
                break;
            case "number":
                request.FileCreationNumber = 10_000;
                break;
            case "centre":
                request.DestinationDataCentre = "610";
                break;
            case "currency":
                request.Currency = "EUR";
                break;
            default:
                request.Payments.Clear();
                break;
        }

        // Act
        var file = _writer.Write(request);

        // Assert
        Assert.Single(file.Errors);
        Assert.Null(file.Content);
    }

    [Theory]
    [InlineData("12345001", "000112345")]
    [InlineData("000112345", "000112345")]
    [InlineData("12345000", null)]
    [InlineData("100112345", null)]
    [InlineData("1234", null)]
    [InlineData(null, null)]
    public void TryNormalize_ChequeAndPaperlessForms_AreOneNumber(string value, string expected)
    {
        // Act
        var valid = CanadianInstitutionNumbers.TryNormalize(value, out var number);

        // Assert
        Assert.Equal((expected is not null, expected), (valid, number));
    }

    private static string[] Records(EftFileResult file)
        => file.Content.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private static EftPayment Payment(decimal amount = 10m, EftDirection direction = EftDirection.Credit, string name = "Pat Doe")
        => new()
        {
            Direction = direction,
            TransactionCode = EftTransactionCodes.Miscellaneous,
            Amount = amount,
            FundsDate = new DateOnly(2023, 10, 2),
            InstitutionNumber = "000112345",
            AccountNumber = "1234567",
            Name = name,
        };

    private static EftFileRequest Request(params EftPayment[] payments)
        => new()
        {
            OriginatorId = "TWCMS10201",
            DestinationDataCentre = "00610",
            FileCreationNumber = 42,
            CreationDate = new DateOnly(2023, 9, 30),
            ShortName = "CANADIANCO",
            LongName = "CANADIAN COMPUTER COMPANY",
            DirectClearerUserId = "TWCMS10201",
            ReturnInstitutionNumber = "000410202",
            ReturnAccountNumber = "01111122222",
            Payments = [.. payments],
        };
}
