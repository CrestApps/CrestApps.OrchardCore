using System.Globalization;
using System.Text;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.EftOrigination;

/// <summary>
/// EFT payments from the disbursement to the bank's file, its numbers and what the bank sends back.
/// </summary>
public sealed class EftDirectDepositTests
{
    private static readonly DateOnly _arrival = new(2026, 11, 16);

    [Fact]
    public async Task Release_PayAndAnotherPayment_WritesOneFileWithTheirCodesAndReferences()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync(profile => profile.TransactionCode = "460");
        var pay = await context.DisburseAsync(origin, await context.PayeeAsync(), "statement-1", purpose: BankPaymentPurposes.Payroll);
        var bill = await context.DisburseAsync(origin, await context.PayeeAsync("lee"), "bill-1", 99.95m);

        // Act
        var (batch, errors) = await context.ReleaseAsync(pay, bill);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("eft-20261113-0001.txt", batch.FileName);
        Assert.Equal((DisbursementStatus.Submitted, DisbursementStatus.Submitted), (pay.Status, bill.Status));
        Assert.Equal(("0000000001-000001", "0000000001-000002"), (pay.TraceNumber, bill.TraceNumber));
        var records = await RecordsAsync(context, batch);
        Assert.Equal("ACZ", string.Concat(records.Select(record => record[0])));
        Assert.Equal("200" + "0000125050" + "026320" + "000112345" + "1234567     ", records[1].Substring(24, 40));
        Assert.Equal("460" + "0000009995", records[1].Substring(264, 13));
        Assert.Contains("0000000001-000002", records[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Release_FilesInOrder_CountOnFromTheFirstNumberAndStartOverAfter9999()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync(profile => profile.FirstFileCreationNumber = 9999);
        var payee = await context.PayeeAsync();

        // Act
        var (last, _) = await context.ReleaseAsync(await context.DisburseAsync(origin, payee, "1"));
        var (first, _) = await context.ReleaseAsync(await context.DisburseAsync(origin, payee, "2"));

        // Assert
        Assert.Equal("9999", (await RecordsAsync(context, last))[0].Substring(20, 4));
        Assert.Equal("0001", (await RecordsAsync(context, first))[0].Substring(20, 4));
    }

    [Fact]
    public async Task Release_MoreThanTheLimit_IsRefusedAndTakesNoFileNumber()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync(limit: 100m);
        var payee = await context.PayeeAsync();

        // Act
        var (_, errors) = await context.ReleaseAsync(await context.DisburseAsync(origin, payee, "1", 100.01m));
        var (sent, _) = await context.ReleaseAsync(await context.DisburseAsync(origin, payee, "2", 100m));

        // Assert
        Assert.Single(errors);
        Assert.Equal("eft-20261113-0001.txt", sent.FileName);
    }

    [Fact]
    public async Task Release_WithoutAnOriginator_SaysWhatToSetUp()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.Banking.CreateCanadianAsync("7654321", name: "Operating");
        var payment = await context.DisburseAsync(origin, await context.PayeeAsync(), "1");

        // Act
        var (batch, errors) = await context.ReleaseAsync(payment);

        // Assert
        Assert.Contains("EFT originator", Assert.Single(errors), StringComparison.Ordinal);
        Assert.False(batch.HasFile);
    }

    [Fact]
    public async Task CreateBatch_OfTheOtherCountrysDollars_IsRefusedByBothProviders()
    {
        // Arrange: both features are on.
        var context = new EftOriginationTestContext();
        var service = context.Disbursements.Service;
        var american = await context.Disbursements.AchAsync(await context.Disbursements.OriginAsync(), await context.Disbursements.PayeeAsync());
        var canadian = await context.DisburseAsync(await context.OriginAsync(), await context.PayeeAsync("kim"), "1");
        american.Method = DisbursementsConstants.Methods.Eft;
        canadian.Method = DisbursementsConstants.Methods.Ach;

        // Act
        var (eft, eftProblems) = await service.CreateBatchAsync(DisbursementsConstants.Providers.Eft, [american.ItemId], _arrival, TestContext.Current.CancellationToken);
        var (ach, achProblems) = await service.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, [canadian.ItemId], _arrival, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(eft);
        Assert.Contains("No EFT file format", Assert.Single(eftProblems), StringComparison.Ordinal);
        Assert.Null(ach);
        Assert.Contains("United States dollars only", Assert.Single(achProblems), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindBankTransferMethod_WithBothFeaturesOn_FollowsTheAccount()
    {
        // Arrange
        var context = new EftOriginationTestContext();

        // Act
        var american = await context.Disbursements.Service.FindBankTransferMethodAsync(await context.Disbursements.OriginAsync(), TestContext.Current.CancellationToken);
        var canadian = await context.Disbursements.Service.FindBankTransferMethodAsync(await context.OriginAsync(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((DisbursementsConstants.Methods.Ach, DisbursementsConstants.Methods.Eft), (american, canadian));
    }

    [Fact]
    public async Task Release_OfTwoOriginators_GivesReferencesThatNeverRepeat()
    {
        // Arrange: each has a series of file numbers of its own.
        var context = new EftOriginationTestContext();
        var first = await context.OriginAsync();
        var second = await context.OriginAsync(settings => settings.OriginatorId = "CONTOSO002", "Operating", "7654322");

        // Act
        var (one, oneBatch, _) = await context.PayAsync(first, "1");
        var (two, twoBatch, _) = await context.PayAsync(second, "2");

        // Assert
        Assert.Equal(("eft-20261113-0001.txt", "eft-20261113-0001.txt"), (oneBatch.FileName, twoBatch.FileName));
        Assert.NotEqual(one.TraceNumber, two.TraceNumber);
        Assert.All([one, two], payment => Assert.True(payment.TraceNumber.Length <= 19));
    }

    [Fact]
    public async Task SetNextNumber_AfterARefusedFile_CorrectsTheNextOne_AndNeverRepeatsAReference()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync();
        var originator = context.Profiles.Entries.Single();
        var (refused, batch, _) = await context.PayAsync(origin, "1");
        Assert.True(await context.Disbursements.Service.RejectBatchAsync(batch, "Wrong number", TestContext.Current.CancellationToken));
        var untouched = await context.FileService.GetNextNumberAsync(originator, TestContext.Current.CancellationToken);

        // Act
        var problem = await context.FileService.SetNextNumberAsync(originator, 1, TestContext.Current.CancellationToken);
        var (sent, again, _) = await context.PayAsync(origin, "2");

        // Assert
        Assert.Equal(2, untouched);
        Assert.Null(problem);
        Assert.Equal("eft-20261113-0001.txt", again.FileName);
        Assert.NotEqual(refused.TraceNumber, sent.TraceNumber);
        Assert.Equal((1, 2), (await context.FileService.GetLastNumberAsync(originator, TestContext.Current.CancellationToken), await context.FileService.GetNextNumberAsync(originator, TestContext.Current.CancellationToken)));
        Assert.NotNull(await context.FileService.SetNextNumberAsync(originator, 10_000, TestContext.Current.CancellationToken));
        Assert.NotNull(await context.FileService.SetNextNumberAsync(originator, 0, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Release_WhileAnotherFileTakesANumber_LeavesTheBatchOpen()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync();
        context.Numbers.IsBusy = true;

        // Act
        var (_, batch, errors) = await context.PayAsync(origin, "1");
        context.Numbers.IsBusy = false;
        var status = batch.Status;
        var later = await context.Disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Try again in a moment", Assert.Single(errors), StringComparison.Ordinal);
        Assert.Equal(DisbursementBatchStatus.Open, status);
        Assert.Empty(later);
        Assert.Equal("eft-20261113-0001.txt", batch.FileName);
    }

    [Theory]
    [InlineData("number changed", "not verified any more")]
    [InlineData("closed", "not verified any more")]
    [InlineData("not a deposit account", "checking or savings")]
    [InlineData("another country", "is not in CA")]
    [InlineData("gone", "no longer exists")]
    [InlineData("prenote", "test entry")]
    [InlineData("bad name", "letters A to Z")]
    [InlineData("past", "in the past")]
    [InlineData("too far ahead", "173 days")]
    public async Task Release_WhatCannotBeSent_IsRefusedBeforeAnAccountNumberIsRead(string what, string expected)
    {
        // Arrange: it changed after the payment was batched.
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync();
        var payee = await context.PayeeAsync();
        var payment = await context.DisburseAsync(origin, payee, "1");
        var (batch, problems) = await context.Disbursements.Service.CreateBatchAsync(DisbursementsConstants.Providers.Eft, [payment.ItemId], _arrival, TestContext.Current.CancellationToken);
        Assert.Empty(problems);

        switch (what)
        {
            case "number changed":
                Assert.Empty(context.Banking.Service.ApplyNumbers(payee, "12345-001", "9999999"));
                await context.Banking.Manager.UpdateAsync(payee, cancellationToken: TestContext.Current.CancellationToken);
                break;
            case "closed":
                Assert.True(await context.Banking.Service.ChangeStatusAsync(payee, BankAccountStatus.Closed, "Left", cancellationToken: TestContext.Current.CancellationToken));
                break;
            case "not a deposit account":
                payee.Kind = BankAccountKind.CreditCard;
                break;
            case "another country":
                payee.Country = "US";
                break;
            case "gone":
                context.Banking.Store.Entries.Remove(payee);
                break;
            case "prenote":
                payment.IsPrenote = true;
                break;
            case "bad name":
                payment.PayeeName = "\u0391\u03bb\u03ad\u03be\u03b7\u03c2";
                break;
            case "past":
                batch.EffectiveDate = new DateOnly(2026, 11, 12);
                break;
            default:
                batch.EffectiveDate = new DateOnly(2027, 12, 31);
                break;
        }

        // Act
        var errors = await context.Disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(expected, Assert.Single(errors), StringComparison.Ordinal);
        Assert.Equal((DisbursementBatchStatus.Open, false, 0), (batch.Status, batch.HasFile, context.Reveals));
    }

    [Theory]
    [InlineData(null, 173)]
    [InlineData(45, 45)]
    public async Task CreateBatch_TooFarAhead_IsRefusedWithTheBanksLimit(int? setting, int days)
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync(settings => settings.MaxDaysAhead = setting);
        var payment = await context.DisburseAsync(origin, await context.PayeeAsync(), "1");
        var today = new DateOnly(2026, 11, 13);

        // Act
        var (late, problems) = await context.Disbursements.Service.CreateBatchAsync(DisbursementsConstants.Providers.Eft, [payment.ItemId], today.AddDays(days + 1), TestContext.Current.CancellationToken);
        var (last, _) = await context.Disbursements.Service.CreateBatchAsync(DisbursementsConstants.Providers.Eft, [payment.ItemId], today.AddDays(days), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(late);
        Assert.Contains($"{days} days ahead", Assert.Single(problems), StringComparison.Ordinal);
        Assert.NotNull(last);
    }

    [Fact]
    public async Task Settle_WaitsUntilTheFileIsRecordedAsSent_ByAPersonAndByTheWorkflow()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var service = context.Disbursements.Service;
        var (payment, batch, _) = await context.PayAsync(await context.OriginAsync(), "1");
        context.Banking.Now = context.Banking.Now.AddDays(10);

        // Act
        var byHand = await service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);
        var byWorkflow = await service.SettleReleasedBatchesAsync(2, TestContext.Current.CancellationToken);
        var reason = await service.CheckSettleAsync(batch, TestContext.Current.CancellationToken);
        var sent = await service.MarkBatchSentAsync(batch, TestContext.Current.CancellationToken);
        var sentAgain = await service.MarkBatchSentAsync(batch, TestContext.Current.CancellationToken);
        var tooEarly = await service.SettleReleasedBatchesAsync(2, TestContext.Current.CancellationToken);
        context.Banking.Now = context.Banking.Now.AddDays(3);
        var settled = await service.SettleReleasedBatchesAsync(2, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((0, 0, 0, 1), (byHand, byWorkflow, tooEarly, settled));
        Assert.Contains("not recorded as sent", reason, StringComparison.Ordinal);
        Assert.Equal((true, false), (sent, sentAgain));
        Assert.Equal(DisbursementStatus.Settled, payment.Status);
    }

    [Fact]
    public async Task MarkBatchSent_OfAnAchBatch_IsRefused_BecauseItsFileHasItsOwnRecord()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var payment = await context.Disbursements.AchAsync(await context.Disbursements.OriginAsync(), await context.Disbursements.PayeeAsync());
        var (batch, _) = await context.Disbursements.Service.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, [payment.ItemId], _arrival, TestContext.Current.CancellationToken);
        await context.Disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Act + Assert
        Assert.False(await context.Disbursements.Service.MarkBatchSentAsync(batch, TestContext.Current.CancellationToken));
        Assert.Null(batch.DeliveredUtc);
    }

    [Fact]
    public async Task RecordDownload_SaysWhoTookTheFileAndWhen()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var (_, batch, _) = await context.PayAsync(await context.OriginAsync(), "1");

        // Act
        var recorded = await context.Disbursements.Service.RecordDownloadAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(recorded);
        Assert.Equal((context.Banking.Now, null), (batch.DownloadedUtc, batch.DeliveredUtc));
    }

    [Fact]
    public async Task CreateTest_FollowsTheBanksRules_AndTakesNoNumber()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync(settings =>
        {
            settings.FirstLine = "$$AAPDCPA1464[TEST[NL$$";
            settings.TestFileNumber = "TEST";
        });

        // Act
        var test = await context.FileService.CreateTestAsync(context.Profiles.Entries.Single(), TestContext.Current.CancellationToken);
        var (_, batch, _) = await context.PayAsync(origin, "1");

        // Assert
        Assert.True(test.Succeeded, string.Join(" ", test.Errors));
        var lines = Encoding.ASCII.GetString(test.File.Content).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("$$AAPDCPA1464[TEST[NL$$", lines[0]);
        Assert.Equal("TEST", lines[1].Substring(20, 4));
        Assert.Equal("0000000100", lines[2].Substring(27, 10));
        Assert.Equal("eft-20261113-0001.txt", batch.FileName);
        Assert.Equal("0001", (await RecordsAsync(context, batch))[1].Substring(20, 4));
    }

    [Theory]
    [InlineData("2026-11-12", "2026-11-13")]
    [InlineData("2026-11-13", "2026-11-16")]
    [InlineData("2026-11-14", "2026-11-16")]
    public async Task NextArrivalDate_SkipsTheWeekend(string day, string expected)
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync();

        // Act
        var next = await context.FileService.GetNextArrivalDateAsync(origin.ItemId, DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, next.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task ABankAccountOfAnOriginator_IsInUse()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var origin = await context.OriginAsync();
        var free = await context.Banking.CreateCanadianAsync("5555555", new PartyRef("Staff", "kim"));
        var usage = new EftOriginationBankAccountUsage(context.Profiles, RecipeRoundTrip.Localizer<EftOriginationBankAccountUsage>());

        // Act + Assert
        Assert.NotNull(await usage.GetUsageAsync(origin, TestContext.Current.CancellationToken));
        Assert.Null(await usage.GetUsageAsync(free, TestContext.Current.CancellationToken));
    }

    private static async Task<string[]> RecordsAsync(EftOriginationTestContext context, DisbursementBatch batch)
        => Encoding.ASCII.GetString(await context.Disbursements.Files.ReadAsync(batch.ItemId, TestContext.Current.CancellationToken))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
}
