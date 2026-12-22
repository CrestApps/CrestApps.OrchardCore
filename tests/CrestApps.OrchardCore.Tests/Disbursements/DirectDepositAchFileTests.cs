using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;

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
        var result = await context.Ach.FileService.RejectAsync(file.ItemId, "Wrong company id", TestContext.Current.CancellationToken);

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

    private static async Task<(DisbursementBatch Batch, Disbursement Disbursement)> ReleaseAsync(DisbursementsTestContext context)
    {
        var ach = await context.AchAsync(await context.OriginAsync(), await context.PayeeAsync());
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [ach.ItemId], _arrival, TestContext.Current.CancellationToken);

        Assert.Empty(await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken));

        return (batch, ach);
    }
}
