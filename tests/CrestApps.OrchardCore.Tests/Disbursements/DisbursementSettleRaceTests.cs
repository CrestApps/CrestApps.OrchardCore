using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.Tests.AchOrigination;

namespace CrestApps.OrchardCore.Tests.Disbursements;

/// <summary>
/// A batch is recorded as paid under the locks its bank file and its release use, so a return or a rejection made at the
/// same moment is never written over.
/// </summary>
public sealed class DisbursementSettleRaceTests
{
    [Fact]
    public async Task SettleBatchAsync_WaitsForAReturnOfItsFile_AndPaysOnlyTheOthers()
    {
        // Arrange: an import holds the file while it returns the first payment.
        var context = new DisbursementsTestContext();
        var (batch, first, second) = await ReleaseAsync(context);
        var import = await context.Locks.AcquireLockAsync("AchOrigination:File:" + context.Ach.Files.Entries[0].ItemId);

        // Act
        var settle = context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);
        var settledFirst = await Task.WhenAny(settle, Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken)) == settle;
        await context.Service.MarkClosedAsync(first, DisbursementStatus.Returned, "R01", null, TestContext.Current.CancellationToken);
        await import.DisposeAsync();
        var settled = await settle;

        // Assert
        Assert.False(settledFirst);
        Assert.Equal(1, settled);
        Assert.Equal((DisbursementStatus.Returned, DisbursementStatus.Settled), (first.Status, second.Status));
        Assert.DoesNotContain(context.Observer.Changes, change => change.Disbursement == first && change.Kind == DisbursementChangeKind.Settled);
    }

    [Fact]
    public async Task SettleBatchAsync_WaitsForARejectionOfItsFile_AndPaysNothing()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (batch, first, second) = await ReleaseAsync(context);
        var rejection = await context.Locks.AcquireLockAsync("AchOrigination:File:" + context.Ach.Files.Entries[0].ItemId);

        // Act
        var settle = context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);
        var settledFirst = await Task.WhenAny(settle, Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken)) == settle;
        await context.Service.RejectBatchAsync(batch, "The bank refused it", TestContext.Current.CancellationToken);
        await rejection.DisposeAsync();
        var settled = await settle;

        // Assert
        Assert.False(settledFirst);
        Assert.Equal(0, settled);
        Assert.Equal(DisbursementBatchStatus.Canceled, batch.Status);
        Assert.Equal((DisbursementStatus.Failed, DisbursementStatus.Failed), (first.Status, second.Status));
    }

    [Fact]
    public async Task SettleBatchAsync_WaitsForWhatIsChangingTheBatch()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (batch, first, _) = await ReleaseAsync(context);
        var other = await context.Locks.AcquireLockAsync("Disbursements:Batch:" + batch.ItemId);

        // Act
        var settle = context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);
        var settledFirst = await Task.WhenAny(settle, Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken)) == settle;
        await other.DisposeAsync();
        var settled = await settle;

        // Assert
        Assert.False(settledFirst);
        Assert.Equal((2, DisbursementStatus.Settled), (settled, first.Status));
    }

    [Fact]
    public async Task TheReturnOfAPayment_WaitsForTheSettlement_AndReturnsIt()
    {
        // Arrange: the settlement came first.
        var context = new DisbursementsTestContext();
        var (batch, first, _) = await ReleaseAsync(context);
        await context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);

        // Act
        var result = await context.Ach.ReturnService.ImportAsync(new global::CrestApps.OrchardCore.Banking.AchOrigination.Models.AchReturnImportRequest
        {
            Content = AchReturnFiles.Build(new AchReturnFiles.Line(first.TraceNumber, "R01", (long)(first.Amount * 100))),
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((1, DisbursementStatus.Returned), (result.Returned, first.Status));
    }

    [Theory]
    [InlineData(255, true)]
    [InlineData(256, false)]
    public async Task CreateAsync_ANameLongerThanItsColumn_IsRefused(int length, bool succeeds)
    {
        // Arrange
        var context = new DisbursementsTestContext();

        // Act
        var result = await context.Service.CreateAsync(new DisbursementRequest { PayeeName = new string('n', length), Amount = 5, Currency = "USD", Method = "Manual", IdempotencyKey = "m1" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(succeeds, result.Succeeded);
        Assert.Equal(succeeds ? 0 : 1, result.Errors.Count);
    }

    [Theory]
    [InlineData("amount", true)]
    [InlineData("bank", true)]
    [InlineData("account", true)]
    [InlineData("dishonored", true)]
    [InlineData("collection", false)]
    [InlineData("notice", false)]
    public async Task APaymentAReturnNames_IsNotRecordedAsPaid_UntilAPersonSaysThatItWasNotReturned(string line, bool held)
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (batch, first, second) = await ReleaseAsync(context);
        var entry = new AchReturnFiles.Line(first.TraceNumber, "R01", 1000);
        await ImportAsync(context, line switch
        {
            "amount" => entry with { AmountCents = 9999 },
            "bank" => entry with { ReceivingDfi = "01100001" },
            "account" => entry with { AccountNumber = "777000777" },
            "dishonored" => entry with { Code = "R61" },
            "collection" => entry with { IsDebit = true },
            _ => entry with { Code = "C01", AmountCents = 0, CorrectedData = "987654321" },
        });
        context.Banking.Now = context.Banking.Now.AddDays(10);

        // Act
        var byTask = await context.Service.SettleReleasedBatchesAsync(3, TestContext.Current.CancellationToken);
        var (status, batchStatus) = (first.Status, batch.Status);
        var reason = await context.Service.CheckSettleAsync(batch, TestContext.Current.CancellationToken);

        foreach (var item in context.Ach.Items.Entries.ToList())
        {
            var confirmed = await context.Ach.ReturnService.ConfirmNotReturnedAsync(item.ItemId, [first.ItemId], "Asked the bank", SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);

            Assert.Equal(held, confirmed.Succeeded);
        }

        await context.Service.SettleReleasedBatchesAsync(3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(held ? 1 : 2, byTask);
        Assert.Equal(held ? (DisbursementStatus.Submitted, DisbursementBatchStatus.Released) : (DisbursementStatus.Settled, DisbursementBatchStatus.Settled), (status, batchStatus));
        Assert.Equal(held, reason?.Contains("ACH returns", StringComparison.Ordinal) == true);
        Assert.Equal((DisbursementStatus.Settled, DisbursementStatus.Settled, DisbursementBatchStatus.Settled), (first.Status, second.Status, batch.Status));
    }

    [Theory]
    [InlineData("R01", false)]
    [InlineData("R01", true)]
    [InlineData("R61", false)]
    [InlineData("R61", true)]
    public async Task AReviewedReturn_StillHoldsItsPayment_WhileNobodySaidThatThePaymentStands(string code, bool withoutAccess)
    {
        // Arrange: a person who may not see the payment finds no payment for the return.
        var context = new DisbursementsTestContext();
        var (batch, first, second) = await ReleaseAsync(context);
        var access = withoutAccess ? new SourceAccessFilter(["PayStatement"], []) : SourceAccessFilter.Unrestricted;
        var item = Assert.Single((await context.Ach.ReturnService.ImportAsync(new AchReturnImportRequest
        {
            Content = AchReturnFiles.Build(new AchReturnFiles.Line(first.TraceNumber, code, 9999)),
            Access = access,
        }, TestContext.Current.CancellationToken)).Items);

        // Act
        var reviewed = await context.Ach.ReturnService.ReviewAsync(item.ItemId, "Not ours", access, TestContext.Current.CancellationToken);
        await context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);
        var reason = await context.Service.CheckSettleAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(reviewed);
        Assert.Equal((DisbursementStatus.Submitted, DisbursementStatus.Settled, DisbursementBatchStatus.Released), (first.Status, second.Status, batch.Status));
        Assert.Contains("ACH returns", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReturnReceivedBeforeThePaymentWasMade_IsNotAboutIt()
    {
        // Arrange: an older payroll system used the same trace numbers.
        var context = new DisbursementsTestContext();
        var (batch, first, second) = await ReleaseAsync(context);
        await ImportAsync(context, new AchReturnFiles.Line(first.TraceNumber, "R01", 9999));
        var item = context.Ach.Items.Entries[0];
        item.ReceivedUtc = context.Banking.Now.AddDays(-1);

        // Act
        var offered = await context.Ach.ReturnService.ListPaymentsAsync(item.ItemId, null, TestContext.Current.CancellationToken);
        var held = await context.Ach.ReturnService.ListHeldPaymentsAsync(item.ItemId, null, TestContext.Current.CancellationToken);
        var applied = await context.Ach.ReturnService.ApplyToPaymentAsync(item.ItemId, first.ItemId, null, TestContext.Current.CancellationToken);
        var settled = await context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(offered);
        Assert.Empty(held);
        Assert.False(applied.Succeeded);
        Assert.Equal(2, settled);
        Assert.Equal((DisbursementStatus.Settled, DisbursementStatus.Settled, DisbursementBatchStatus.Settled), (first.Status, second.Status, batch.Status));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReturnOfABatchFromBeforeFilesWereRecorded_HoldsItsPayment_ThoughTheFileWasRecordedLater(bool isUnknown)
    {
        // Arrange: the return came between the release and the day the file got its record, or nobody knows when.
        var context = new DisbursementsTestContext();
        var (batch, first, second) = await ReleaseAsync(context);
        context.ForgetFiles();
        batch.DeliveredUtc = null;
        context.Banking.Now = context.Banking.Now.AddHours(1);
        await ImportAsync(context, new AchReturnFiles.Line(first.TraceNumber, "R01", 9999));
        context.Banking.Now = context.Banking.Now.AddHours(1);

        if (isUnknown)
        {
            context.Ach.Items.Entries[0].ReceivedUtc = default;
        }

        Assert.NotNull((await context.Registrar.FindOrRegisterAsync(batch, TestContext.Current.CancellationToken)).File);
        await context.SendFileAsync(batch);

        // Act
        var settled = await context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);
        var held = await context.Ach.ReturnService.ListHeldPaymentsAsync(context.Ach.Items.Entries[0].ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, settled);
        Assert.Equal((DisbursementStatus.Submitted, DisbursementStatus.Settled), (first.Status, second.Status));
        Assert.Equal(first.ItemId, Assert.Single(held).OwnerId);
    }

    [Fact]
    public async Task ApplyToPaymentAsync_ReturnsTheDisbursementThePersonChose_AndTheRestIsPaid()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var (batch, first, second) = await ReleaseAsync(context);
        await ImportAsync(context, new AchReturnFiles.Line(first.TraceNumber, "R01", 9999));

        // Act
        var result = await context.Ach.ReturnService.ApplyToPaymentAsync(context.Ach.Items.Entries[0].ItemId, first.ItemId, CrestApps.OrchardCore.SourceAccess.SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        await context.Service.SettleBatchAsync(batch, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal((DisbursementStatus.Returned, "R01"), (first.Status, first.FailureCode));
        Assert.Equal((DisbursementStatus.Settled, DisbursementBatchStatus.Settled), (second.Status, batch.Status));
    }

    internal static Task ImportAsync(DisbursementsTestContext context, params AchReturnFiles.Line[] lines)
        => context.Ach.ReturnService.ImportAsync(new global::CrestApps.OrchardCore.Banking.AchOrigination.Models.AchReturnImportRequest { Content = AchReturnFiles.Build(lines) }, TestContext.Current.CancellationToken);

    internal static async Task<(DisbursementBatch Batch, Disbursement First, Disbursement Second)> ReleaseAsync(DisbursementsTestContext context)
    {
        var origin = await context.OriginAsync();
        var first = await context.AchAsync(origin, await context.PayeeAsync(), 10m, "statement-1");
        var second = await context.AchAsync(origin, await context.PayeeAsync("5550001112222", staffId: "lee"), 20m, "statement-2");
        var (batch, problems) = await context.Service.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, [first.ItemId, second.ItemId], AchOriginationTestContext.Arrival, TestContext.Current.CancellationToken);

        Assert.Empty(problems);
        Assert.Empty(await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken));
        await context.SendFileAsync(batch);

        return (batch, first, second);
    }
}
