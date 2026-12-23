using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// A payment a return names is held until the return is applied or a person who may act on the payment says that it was
/// not returned.
/// </summary>
public sealed class AchReturnHoldTests
{
    private static readonly SourceAccessFilter _stranger = new([AchReturnTest.Source], []);

    [Fact]
    public async Task ConfirmNotReturnedAsync_IsRefused_ToWhoMayNotActOnThePayment_AndNothingIsRecorded()
    {
        // Arrange: someone who may not see the payment imported the return and reviewed it.
        var test = await AchReturnTest.CreateAsync();
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")), access: _stranger)).Items);
        await test.Context.ReturnService.ReviewAsync(item.ItemId, "Not ours", _stranger, TestContext.Current.CancellationToken);

        // Act
        var hidden = await ListAsync(test, item, _stranger);
        var refused = await ConfirmAsync(test, item, _stranger, "p1");
        var (before, status) = (item.NotReturned.Count, item.Status);
        var seen = await ListAsync(test, item);
        var confirmed = await ConfirmAsync(test, item, null, "p1");

        // Assert
        Assert.Empty(hidden);
        Assert.False(refused.Succeeded);
        Assert.Equal((0, AchReturnItemStatus.Reviewed), (before, status));
        Assert.Equal(["p1"], seen);
        Assert.True(confirmed.Succeeded, confirmed.Message);
        Assert.Equal(["p1"], item.NotReturned);
        Assert.Empty(await ListAsync(test, item));
    }

    [Fact]
    public async Task ConfirmNotReturnedAsync_OfOneOfSeveral_LeavesTheReturnOpen_UntilAllAreAnswered()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        test.Second.TraceNumber = test.First.TraceNumber;
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")))).Items);

        // Act
        var first = await ConfirmAsync(test, item, null, "p1");
        var (status, left) = (item.Status, await ListAsync(test, item));
        var again = await ConfirmAsync(test, item, null, "p1");
        var reviewed = await test.Context.ReturnService.ReviewAsync(item.ItemId, "Not ours", null, TestContext.Current.CancellationToken);
        var second = await ConfirmAsync(test, item, null, "p2");

        // Assert
        Assert.True(first.Succeeded, first.Message);
        Assert.Equal(AchReturnItemStatus.NeedsReview, status);
        Assert.Equal(["p2"], left);
        Assert.False(again.Succeeded);
        Assert.False(reviewed);
        Assert.True(second.Succeeded, second.Message);
        Assert.Equal((AchReturnItemStatus.Reviewed, "Asked the bank"), (item.Status, item.Note));
        Assert.Empty(test.Handler.Returned);
    }

    [Theory]
    [InlineData()]
    [InlineData("p2")]
    [InlineData("p1", "p2")]
    public async Task ConfirmNotReturnedAsync_WithAPaymentTheReturnDoesNotName_RecordsNothing(params string[] ownerIds)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R61")))).Items);

        // Act
        var result = await ConfirmAsync(test, item, null, ownerIds);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(item.NotReturned);
        Assert.Equal(AchReturnItemStatus.NeedsReview, item.Status);
    }

    [Fact]
    public async Task ANoticeOfChange_HoldsNoPayment()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Notice(test.First, "C01", "987654321")))).Items);

        // Act + Assert
        Assert.Empty(await ListAsync(test, item));
        Assert.False((await ConfirmAsync(test, item, null, "p1")).Succeeded);
        Assert.Equal(AchReturnItemStatus.Pending, item.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReviewedReturn_CanStillBeAppliedToItsPayment_AlsoAfterAPersonWasWrong(bool confirmed)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01") with { AmountCents = 9999 }))).Items);

        if (confirmed)
        {
            Assert.True((await ConfirmAsync(test, item, null, "p1")).Succeeded);
        }
        else
        {
            Assert.True(await test.Context.ReturnService.ReviewAsync(item.ItemId, "Looked at it", null, TestContext.Current.CancellationToken));
        }

        // Act
        var result = await test.Context.ReturnService.ApplyToPaymentAsync(item.ItemId, "p1", null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal([("p1", "R01")], test.Handler.Returned);
        Assert.Equal((AchReturnItemStatus.Applied, 0), (item.Status, item.NotReturned.Count));
    }

    [Fact]
    public async Task AReturnAPersonAnswered_IsNotTakenUpAgain_WhenItsFileIsImportedAgain()
    {
        // Arrange: nobody could see the payment at first, so the return names none.
        var test = await AchReturnTest.CreateAsync();
        var file = AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01"));
        var item = Assert.Single((await test.ImportAsync(file, access: _stranger)).Items);
        await ConfirmAsync(test, item, null, "p1");

        // Act
        var result = await test.ImportAsync(file);

        // Assert
        Assert.Equal((1, 0), (result.AlreadyImported, result.Returned));
        Assert.Equal(AchReturnItemStatus.Reviewed, item.Status);
        Assert.Empty(test.Handler.Returned);
    }

    private static async Task<IEnumerable<string>> ListAsync(AchReturnTest test, AchReturnItem item, SourceAccessFilter access = null)
        => (await test.Context.ReturnService.ListHeldPaymentsAsync(item.ItemId, access, TestContext.Current.CancellationToken)).Select(payment => payment.OwnerId);

    private static Task<AchReturnActionResult> ConfirmAsync(AchReturnTest test, AchReturnItem item, SourceAccessFilter access, params string[] ownerIds)
        => test.Context.ReturnService.ConfirmNotReturnedAsync(item.ItemId, ownerIds, " Asked the bank ", access, TestContext.Current.CancellationToken);
}
