using System.Text.Json;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// A line of the bank counts as an answer about a file only when its trace number, bank, amount and account number are
/// those of one payment of a file that may have left the site. Anything else waits for a person and leaves the file as
/// it is.
/// </summary>
public sealed class AchReturnFitTests
{
    [Theory]
    [InlineData("bank", false)]
    [InlineData("bank", true)]
    [InlineData("amount", false)]
    [InlineData("amount", true)]
    [InlineData("account", false)]
    [InlineData("account", true)]
    [InlineData("several", false)]
    [InlineData("several", true)]
    [InlineData("notice bank", false)]
    [InlineData("notice bank", true)]
    [InlineData("notice several", false)]
    [InlineData("notice several", true)]
    [InlineData("not sent", false)]
    [InlineData("not sent", true)]
    [InlineData("notice not sent", false)]
    [InlineData("notice not sent", true)]
    public async Task ALineThatIsNoAnswer_LeavesTheFileAsItWas(string reason, bool reject)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync(sent: false);

        if (reason.EndsWith("several", StringComparison.Ordinal))
        {
            test.Second.TraceNumber = test.First.TraceNumber;
        }

        var line = AchReturnFiles.Return(test.First, "R01");
        var notice = AchReturnFiles.Notice(test.First, "C01", "987654321");
        var sent = reason switch
        {
            "bank" => line with { ReceivingDfi = "01100001" },
            "amount" => line with { AmountCents = 9999 },
            "account" => line with { AccountNumber = "777000777" },
            "notice bank" => notice with { ReceivingDfi = "01100001" },
            "notice several" or "notice not sent" => notice,
            _ => line,
        };

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(sent), applyNotices: true);
        var (status, processed) = (test.File.Status, test.File.ProcessedUtc);
        var refusal = await test.Context.FileService.CheckSendAsync(test.File, TestContext.Current.CancellationToken);
        var after = reject
            ? await test.Context.FileService.RejectAsync(test.File.ItemId, "Never sent", cancellationToken: TestContext.Current.CancellationToken)
            : await test.Context.FileService.ClaimAsync(test.File.ItemId, "Nightly", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((0, 0, 1), (result.Returned, result.Corrected, result.NeedsReview));
        Assert.Equal((AchFileStatus.Created, null), (status, processed));

        // One that fits the payment of a file nobody sent keeps the site from sending the file by itself. A person may
        // still say that it was never sent.
        var waits = reason.EndsWith("not sent", StringComparison.Ordinal);

        Assert.Equal(waits, refusal is not null);
        Assert.Equal(reject || !waits, after.Succeeded);
        Assert.Empty(test.Handler.Returned);
        Assert.Equal("123456789", await test.NumberOfAsync(test.FirstAccount));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALineThatFits_ForAFileSomeoneDownloaded_RecordsItAsSent(bool notice)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync(sent: false);
        await test.Context.FileService.DownloadAsync(test.File.ItemId, TestContext.Current.CancellationToken);

        // Act
        await test.ImportAsync(AchReturnFiles.Build(notice ? AchReturnFiles.Notice(test.First, "C01", "987654321") : AchReturnFiles.Return(test.First, "R01")));

        // Assert
        Assert.Equal((AchFileStatus.Transmitted, test.Context.Banking.Now), (test.File.Status, test.File.ProcessedUtc));
    }

    [Fact]
    public async Task ALineThatDidNotFit_DoesNotMakeALaterOneWithTheRightAmountOrBank_CountAsImported()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var line = AchReturnFiles.Return(test.First, "R01");
        await test.ImportAsync(AchReturnFiles.Build(line with { AmountCents = 9999 }, line with { ReceivingDfi = "01100001" }));

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(line));
        var again = await test.ImportAsync(AchReturnFiles.Build(line with { AmountCents = 9999 }, line with { ReceivingDfi = "01100001" }, line));

        // Assert
        Assert.Equal((1, 0), (result.Returned, result.AlreadyImported));
        Assert.Equal((0, 3), (again.Returned, again.AlreadyImported));
        Assert.Equal([("p1", "R01")], test.Handler.Returned);
        Assert.Equal(3, test.Context.Items.Entries.Count);
    }

    [Fact]
    public async Task ANoticeThatDidNotFit_DoesNotMakeALaterOneFromTheRightBank_CountAsImported()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var notice = AchReturnFiles.Notice(test.First, "C01", "987654321");
        await test.ImportAsync(AchReturnFiles.Build(notice with { ReceivingDfi = "01100001" }), applyNotices: true);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(notice), applyNotices: true);

        // Assert
        Assert.Equal((1, 0), (result.Corrected, result.AlreadyImported));
        Assert.Equal("987654321", await test.NumberOfAsync(test.FirstAccount));
    }

    [Fact]
    public async Task AReturnRecordedAsReviewedBeforeItsPaymentWasFound_IsAppliedWhenSomeoneWithAccessImportsTheFile()
    {
        // Arrange: the first person may not see the payment, and closes the line.
        var test = await AchReturnTest.CreateAsync();
        var file = AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01"));
        var stranger = new SourceAccessFilter([AchReturnTest.Source], []);
        var item = Assert.Single((await test.ImportAsync(file, access: stranger)).Items);
        await test.Context.ReturnService.ReviewAsync(item.ItemId, "Not ours", stranger, TestContext.Current.CancellationToken);

        // Act
        var stillHidden = await test.ImportAsync(file, access: stranger);
        var (status, note) = (item.Status, item.Note);
        var result = await test.ImportAsync(file);
        var again = await test.ImportAsync(file);

        // Assert
        Assert.Equal((1, AchReturnItemStatus.Reviewed, "Not ours"), (stillHidden.AlreadyImported, status, note));
        Assert.Equal((1, 1), (result.Returned, again.AlreadyImported));
        Assert.Equal([("p1", "R01")], test.Handler.Returned);
        Assert.Equal(AchReturnItemStatus.Applied, Assert.Single(test.Context.Items.Entries).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWaitingLineOfAPayment_StaysAsItIs_WhenSomeoneWhoMayNotSeeThePaymentImportsTheFileAgain(bool isNotice)
    {
        // Arrange: it waits for its file to be recorded as sent.
        var test = await AchReturnTest.CreateAsync(sent: false);
        var file = AchReturnFiles.Build(isNotice ? AchReturnFiles.Notice(test.First, "C01", "987654321") : AchReturnFiles.Return(test.First, "R01"));
        var item = Assert.Single((await test.ImportAsync(file)).Items);
        var before = (item.Status, item.Note, item.CanRetry);

        // Act
        var result = await test.ImportAsync(file, access: new SourceAccessFilter([AchReturnTest.Source], []));

        // Assert
        Assert.Equal((1, 0), (result.AlreadyImported, result.Unmatched));
        Assert.Equal(AchReturnItemStatus.NeedsReview, before.Status);
        Assert.Equal(before, (item.Status, item.Note, item.CanRetry));
        Assert.True(item.CanRetry);
        Assert.Equal("p1", item.OwnerId);
    }

    [Fact]
    public async Task AReturnAPersonReviewedForAPayment_StaysReviewed()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var file = AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01") with { AmountCents = 9999 });
        var item = Assert.Single((await test.ImportAsync(file)).Items);
        await test.Context.ReturnService.ReviewAsync(item.ItemId, "Another business", SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);

        // Act
        var again = await test.ImportAsync(file);

        // Assert
        Assert.Equal((1, AchReturnItemStatus.Reviewed), (again.AlreadyImported, item.Status));
        Assert.Empty(test.Handler.Returned);
    }

    [Theory]
    [InlineData("123456789", true)]
    [InlineData("XXXXX6789", true)]
    [InlineData("*****6789", true)]
    [InlineData("XXXX", true)]
    [InlineData("", true)]
    [InlineData("123456780", false)]
    [InlineData("999956789", false)]
    [InlineData("XXXXX1111", false)]
    public async Task TheAccountNumberOfALine_IsComparedWithTheOneThePaymentWentTo_WhenTheBankGivesIt(string number, bool fits)
    {
        // Arrange
        var returns = await AchReturnTest.CreateAsync();
        var notices = await AchReturnTest.CreateAsync();

        // Act
        var returned = await returns.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(returns.First, "R01") with { AccountNumber = number }));
        var corrected = await notices.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Notice(notices.First, "C01", "987654321") with { AccountNumber = number }), applyNotices: true);

        // Assert
        Assert.Equal(fits ? (1, 0) : (0, 1), (returned.Returned, returned.NeedsReview));
        Assert.Equal(fits ? (1, 0) : (0, 1), (corrected.Corrected, corrected.NeedsReview));
        Assert.Equal(fits ? "R01" : null, returns.First.ReturnCode);
        Assert.Equal(fits ? "987654321" : "123456789", await notices.NumberOfAsync(notices.FirstAccount));

        if (!fits)
        {
            Assert.Contains("another account number", returned.Items[0].Note, StringComparison.Ordinal);
            Assert.Contains("another account number", corrected.Items[0].Note, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheAccountNumberOfALine_IsNeverKept()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01") with { AccountNumber = "777000777" }));

        // Assert
        Assert.DoesNotContain("777000777", JsonSerializer.Serialize(result), StringComparison.Ordinal);
        Assert.DoesNotContain(test.Context.ReturnLog.Entries, entry => entry.Message.Contains("777000777", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("123456789", 1)]
    [InlineData("777000777", 0)]
    public async Task AReturnForAnAccountWhoseNumbersChangedSince_IsComparedWithTheNumberThePaymentWentTo(string number, int returned)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        test.Context.Banking.Now = test.Context.Banking.Now.AddDays(1);
        Assert.Empty(test.Context.Banking.Service.ApplyNumbers(test.FirstAccount, "011000015", "777000777"));

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01") with { AccountNumber = number }));

        // Assert
        Assert.Equal((returned, 1 - returned), (result.Returned, result.NeedsReview));
    }
}
