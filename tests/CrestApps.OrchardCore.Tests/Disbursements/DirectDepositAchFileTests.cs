using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Tests.Disbursements;

/// <summary>
/// Direct Deposit's batches and the ACH files made for them stay in step.
/// </summary>
public sealed class DirectDepositAchFileTests
{
    private static readonly DateOnly _arrival = new(2026, 11, 16);

    [Fact]
    public async Task AReleasedBatch_HasItsFileInTheRegistry_AndMarkingItSentStampsTheBatch()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (batch, ach) = await ReleaseAsync(context);
        var file = await context.Ach.FileService.FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batch.ItemId, TestContext.Current.CancellationToken);

        // Act
        var result = await context.Ach.FileService.MarkTransmittedAsync(file.ItemId, "pat", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(context.Files.Files[batch.ItemId], context.Ach.Contents.Contents[file.ItemId]);
        Assert.Equal(batch.FileName, file.FileName);
        Assert.Equal(ach.TraceNumber, Assert.Single(context.Ach.Entries.Entries).TraceNumber);
        Assert.Equal((file.TransmittedUtc, "pat"), (batch.DeliveredUtc, batch.DeliveredBy));
    }

    [Fact]
    public async Task AFileTheBankRefused_FailsItsDisbursements_AndCancelsTheBatch()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (batch, ach) = await ReleaseAsync(context);
        var file = Assert.Single(context.Ach.Files.Entries);

        // Act
        var result = await context.Ach.FileService.RejectAsync(file.ItemId, "Wrong company id", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(DisbursementStatus.Failed, ach.Status);
        Assert.Contains("Wrong company id", ach.FailureReason, StringComparison.Ordinal);
        Assert.Equal(DisbursementBatchStatus.Canceled, batch.Status);
    }

    [Theory]
    [InlineData("R61")]
    [InlineData("R71")]
    public async Task ADishonoredOrContestedReturn_LeavesTheDisbursementAsItWas(string code)
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (_, ach) = await ReleaseAsync(context);

        // Act
        var result = await context.ReturnAsync(ach, code);

        // Assert
        Assert.Equal((0, 1), (result.Returned, result.NeedsReview));
        Assert.Equal(DisbursementStatus.Submitted, ach.Status);
        Assert.Null(ach.FailureCode);
    }

    [Theory]
    [InlineData("R61")]
    [InlineData("R73")]
    public async Task AFileWithOnlyADishonoredOrContestedReturn_IsHeardByTheObserversAndLogged(string code)
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (_, ach) = await ReleaseAsync(context);

        // Act
        var result = await context.ReturnAsync(ach, code);

        // Assert
        var heard = Assert.Single(context.BatchObserver.Returns);
        var problem = Assert.Single(heard.Problems);
        Assert.Equal((0, 0), (heard.Returned, heard.Corrected));
        Assert.Equal(Assert.Single(result.Problems), problem);
        Assert.Contains(code, problem, StringComparison.Ordinal);
        Assert.Contains(ach.TraceNumber, problem, StringComparison.Ordinal);
        Assert.Contains(problem, Assert.Single(context.Ach.ReturnLog.Entries).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileThatWasCut_IsHeardByTheObserversAndLogged_ThoughItReturnsNothing()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context);

        // Act: the last line of a returned entry stops short.
        var result = await context.Ach.ReturnService.ImportAsync(new AchReturnImportRequest { Content = "799R0302100002" }, TestContext.Current.CancellationToken);

        // Assert
        var heard = Assert.Single(context.BatchObserver.Returns);
        Assert.Equal(0, heard.Returned);
        Assert.Equal(result.Problems, heard.Problems);
        Assert.True(heard.Problems.Count > 1);
        Assert.Contains(heard.Problems[0], Assert.Single(context.Ach.ReturnLog.Entries).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReturn_OfADepositSentBeforeFilesWereRecorded_IsAppliedOnce()
    {
        // Arrange: the registry knows nothing of the file.
        var context = new DisbursementsTestContext();
        var (_, ach) = await ReleaseAsync(context);
        context.Ach.Files.Entries.Clear();
        context.Ach.Entries.Entries.Clear();

        // Act
        var first = await context.ReturnAsync(ach, "R02");
        var second = await context.ReturnAsync(ach, "R02");

        // Assert
        Assert.Equal((1, 1), (first.Returned, second.AlreadyImported));
        Assert.Equal((DisbursementStatus.Returned, "R02"), (ach.Status, ach.FailureCode));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ABatchWhoseFileWasNotSent_IsNeverPaid_ByTheTaskOrByAPerson(bool isBeingSent)
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (batch, ach) = await ReleaseAsync(context);
        var file = Assert.Single(context.Ach.Files.Entries);

        if (isBeingSent)
        {
            await context.Ach.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken);
        }

        context.Banking.Now = context.Banking.Now.AddDays(30);

        // Act
        var byTask = await context.Service.SettleReleasedBatchesAsync(3, TestContext.Current.CancellationToken);
        var byPerson = await context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);
        var (statusBefore, batchBefore) = (ach.Status, batch.Status);
        await context.Ach.FileService.MarkTransmittedAsync(file.ItemId, "pat", TestContext.Current.CancellationToken);
        var once = await context.Service.SettleReleasedBatchesAsync(3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((0, 0), (byTask, byPerson));
        Assert.Equal((DisbursementStatus.Submitted, DisbursementBatchStatus.Released), (statusBefore, batchBefore));
        Assert.Equal((1, DisbursementStatus.Settled), (once, ach.Status));
    }

    [Fact]
    public async Task ABatchMadeBeforeFilesWereRecorded_SettlesByItsAge()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (_, ach) = await ReleaseAsync(context);
        context.Ach.Files.Entries.Clear();
        context.Ach.Entries.Entries.Clear();
        context.Banking.Now = context.Banking.Now.AddDays(30);

        // Act
        var settled = await context.Service.SettleReleasedBatchesAsync(3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((1, DisbursementStatus.Settled), (settled, ach.Status));
    }

    [Fact]
    public async Task ATestEntryWhoseFileWasNotSent_VerifiesNoAccount()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        await context.OriginAsync();
        var payee = await context.PayeeAsync(verified: false);
        var batch = await ReleaseTestEntryAsync(context, payee);
        context.Banking.Now = context.Banking.Now.AddDays(30);

        // Act
        await context.Service.SettleReleasedBatchesAsync(3, TestContext.Current.CancellationToken);
        await context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.VerificationSent, payee.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATestEntryWhoseFileTheBankRefused_LetsTheAccountBeCheckedAgain(bool afterSettling)
    {
        // Arrange
        var context = new DisbursementsTestContext();
        await context.OriginAsync();
        var payee = await context.PayeeAsync(verified: false);
        var batch = await ReleaseTestEntryAsync(context, payee);
        var file = Assert.Single(context.Ach.Files.Entries);

        if (afterSettling)
        {
            await context.SendFileAsync(batch);
            await context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);
            Assert.Equal(BankAccountStatus.Verified, payee.Status);
        }

        // Act
        var rejected = await context.Ach.FileService.RejectAsync(file.ItemId, "Wrong company id", notProcessed: true, TestContext.Current.CancellationToken);
        var statusAfter = payee.Status;
        var second = await ReleaseTestEntryAsync(context, payee);
        await context.SendFileAsync(second);
        await context.Service.SettleBatchAsync(second, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(rejected.Succeeded, rejected.Message);
        Assert.Equal(BankAccountStatus.Unverified, statusAfter);
        Assert.Equal(2, context.Store.Entries.Count);
        Assert.Equal(BankAccountStatus.Verified, payee.Status);
    }

    [Fact]
    public async Task ATestEntryTheBankReturned_IsNotSentAgainForTheSameNumbers()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        await context.OriginAsync();
        var payee = await context.PayeeAsync(verified: false);
        await ReleaseTestEntryAsync(context, payee);
        await context.ReturnAsync(Assert.Single(context.Store.Entries), "R03");

        // Act
        var again = await context.PrenoteVerifier().StartAsync(payee, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.Failed, payee.Status);
        Assert.False(again.Succeeded);
        Assert.Contains("R03", again.Message, StringComparison.Ordinal);
        Assert.Single(context.Store.Entries);
    }

    [Fact]
    public async Task ABatchMadeBeforeFilesWereRecorded_IsClaimedOnce()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (batch, _) = await ReleaseAsync(context);

        // Act
        var claims = await Task.WhenAll(
            context.Service.ClaimFileAsync(batch.ItemId, "Nightly", TestContext.Current.CancellationToken),
            context.Service.ClaimFileAsync(batch.ItemId, "Hourly", TestContext.Current.CancellationToken));

        // Assert
        Assert.Single(claims, claimed => claimed);
        Assert.Equal((context.Banking.Now, null), (batch.DeliveryStartedUtc, batch.DeliveredUtc));
    }

    [Fact]
    public async Task ABatchForADayBanksAreClosed_IsRefusedWhenItIsMade()
    {
        // Arrange: Thanksgiving.
        var context = new DisbursementsTestContext();
        var ach = await context.AchAsync(await context.OriginAsync(), await context.PayeeAsync());

        // Act
        var (batch, problems) = await context.Service.CreateBatchAsync("Nacha", [ach.ItemId], new DateOnly(2026, 11, 26), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(batch);
        Assert.Contains("Banks are closed", Assert.Single(problems), StringComparison.Ordinal);
        Assert.Equal(DisbursementStatus.Pending, ach.Status);
    }

    private static async Task<DisbursementBatch> ReleaseTestEntryAsync(DisbursementsTestContext context, BankAccount payee)
    {
        var started = await context.PrenoteVerifier().StartAsync(payee, TestContext.Current.CancellationToken);

        Assert.True(started.Succeeded, started.Message);
        Assert.True(context.Banking.Service.TrySetStatus(payee, started.Status, null, NachaPrenoteVerifier.VerifierName));
        await context.Banking.Manager.UpdateAsync(payee, cancellationToken: TestContext.Current.CancellationToken);

        var entry = Assert.Single(context.Store.Entries, disbursement => disbursement.Status == DisbursementStatus.Pending);
        var (batch, problems) = await context.Service.CreateBatchAsync("Nacha", [entry.ItemId], _arrival, TestContext.Current.CancellationToken);

        Assert.Empty(problems);
        Assert.Empty(await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken));

        return batch;
    }

    private static async Task<(DisbursementBatch Batch, Disbursement Disbursement)> ReleaseAsync(DisbursementsTestContext context)
    {
        var ach = await context.AchAsync(await context.OriginAsync(), await context.PayeeAsync());
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [ach.ItemId], _arrival, TestContext.Current.CancellationToken);

        Assert.Empty(await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken));

        return (batch, ach);
    }
}
