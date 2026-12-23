using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// A return the site can't place is applied to the payment a person says it is about, and one that waits only for its
/// file to be recorded as sent is tried again.
/// </summary>
public sealed class AchReturnPaymentTests
{
    [Fact]
    public async Task ApplyToPaymentAsync_OfSeveral_ReturnsOnlyTheChosenOne_Once()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        test.Second.TraceNumber = test.First.TraceNumber;
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")))).Items);
        var service = test.Context.ReturnService;

        // Act
        var payments = await service.ListPaymentsAsync(item.ItemId, null, TestContext.Current.CancellationToken);
        var processed = test.Context.Items.Entries[0].IsAnswer;
        var result = await service.ApplyToPaymentAsync(item.ItemId, "p2", null, TestContext.Current.CancellationToken);
        var again = await service.ApplyToPaymentAsync(item.ItemId, "p1", null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["p1", "p2"], payments.Select(payment => payment.OwnerId).Order(StringComparer.Ordinal));
        Assert.False(processed);
        Assert.True(result.Succeeded, result.Message);
        Assert.False(again.Succeeded);
        Assert.Equal([("p2", "R01")], test.Handler.Returned);
        Assert.Equal((AchReturnItemStatus.Applied, "p2", test.File.ItemId), (item.Status, item.OwnerId, item.FileId));
        Assert.Equal((null, "R01"), (test.First.ReturnCode, test.Second.ReturnCode));
        Assert.NotNull(test.File.ProcessedUtc);
    }

    [Theory]
    [InlineData("R61")]
    [InlineData("R73")]
    [InlineData("C01")]
    public async Task ApplyToPaymentAsync_OfSomethingThatIsNoPlainReturn_ChangesNothing(string code)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var line = code == "C01" ? AchReturnFiles.Notice(test.First, code, "987654321") : AchReturnFiles.Return(test.First, code);
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(line))).Items);

        // Act
        var payments = await test.Context.ReturnService.ListPaymentsAsync(item.ItemId, null, TestContext.Current.CancellationToken);
        var result = await test.Context.ReturnService.ApplyToPaymentAsync(item.ItemId, "p1", null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(payments);
        Assert.False(result.Succeeded);
        Assert.Empty(test.Handler.Returned);
    }

    [Fact]
    public async Task ApplyToPaymentAsync_APaymentThePersonMayNotSee_OrOneWithAnotherTraceNumber_IsRefused()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01") with { AmountCents = 9999 }))).Items);
        var stranger = new SourceAccessFilter([AchReturnTest.Source], []);

        // Act
        var hidden = await test.Context.ReturnService.ListPaymentsAsync(item.ItemId, stranger, TestContext.Current.CancellationToken);
        var refused = await test.Context.ReturnService.ApplyToPaymentAsync(item.ItemId, "p1", stranger, TestContext.Current.CancellationToken);
        var other = await test.Context.ReturnService.ApplyToPaymentAsync(item.ItemId, "p2", null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(hidden);
        Assert.False(refused.Succeeded);
        Assert.False(other.Succeeded);
        Assert.Empty(test.Handler.Returned);
        Assert.Equal(AchReturnItemStatus.NeedsReview, item.Status);
    }

    [Fact]
    public async Task ApplyToPaymentAsync_WhileTheFileIsNotRecordedAsSent_IsRefused()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync(sent: false);
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01") with { AmountCents = 9999 }))).Items);

        // Act
        var result = await test.Context.ReturnService.ApplyToPaymentAsync(item.ItemId, "p1", null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains(test.File.FileName, result.Message, StringComparison.Ordinal);
        Assert.Equal((AchFileStatus.Created, null), (test.File.Status, test.File.ProcessedUtc));
    }

    [Theory]
    [InlineData("R61", "A dishonored return changes no payment")]
    [InlineData("R73", "A contested return changes no payment")]
    public async Task ADishonoredOrContestedReturn_TriedAgain_SaysWhatItsImportSays(string code, string note)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync(sent: false);
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, code)))).Items);
        await test.Context.FileService.MarkTransmittedAsync(test.File.ItemId, "pat", TestContext.Current.CancellationToken);

        // Act
        await test.Context.ReturnService.RetryAsync(item.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith(note, item.Note, StringComparison.Ordinal);
        Assert.Equal((AchReturnItemStatus.NeedsReview, false, test.File.ItemId), (item.Status, item.CanRetry, item.FileId));
        Assert.Empty(test.Handler.Returned);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALineForAFileNotRecordedAsSent_IsTakenUp_OnceThePersonMarksTheFileSent(bool byImport)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync(sent: false);
        var file = AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01"), AchReturnFiles.Notice(test.Second, "C01", "987654321"));
        var items = (await test.ImportAsync(file)).Items;
        var early = await test.Context.ReturnService.RetryAsync(items[0].ItemId, null, TestContext.Current.CancellationToken);
        var earlyStatus = early.Status;
        await test.Context.FileService.MarkTransmittedAsync(test.File.ItemId, "pat", TestContext.Current.CancellationToken);

        // Act
        if (byImport)
        {
            await test.ImportAsync(file);
        }
        else
        {
            foreach (var item in items.ToList())
            {
                await test.Context.ReturnService.RetryAsync(item.ItemId, null, TestContext.Current.CancellationToken);
            }
        }

        // Assert
        Assert.Equal(AchReturnItemStatus.NeedsReview, earlyStatus);
        Assert.Equal([("p1", "R01")], test.Handler.Returned);
        Assert.Equal(2, test.Context.Items.Entries.Count);
        Assert.Equal([AchReturnItemStatus.Applied, AchReturnItemStatus.Pending], test.Context.Items.Entries.Select(item => item.Status));
        Assert.All(test.Context.Items.Entries, item => Assert.Equal((test.File.ItemId, false), (item.FileId, item.CanRetry)));
        Assert.NotNull(test.File.ProcessedUtc);
    }
}
