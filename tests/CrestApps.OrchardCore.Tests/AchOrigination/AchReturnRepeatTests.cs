using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// A line of the bank that looks like one that was recorded before is that one again only when nothing says otherwise: a
/// return has a trace number of its own, and a payment made or sent later can't be what the earlier line was about.
/// </summary>
public sealed class AchReturnRepeatTests
{
    private const string OtherTrace = "021000020000077";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALineFromBeforeThePaymentWasMade_IsNotAppliedToIt_ThoughItsFileIsImportedAgain(bool isNotice)
    {
        // Arrange: nobody knew the trace number when the line came. The payment got the same one later.
        var test = await AchReturnTest.CreateAsync();
        var line = isNotice ? AchReturnFiles.Notice(test.First, "C01", "987654321") : AchReturnFiles.Return(test.First, "R01");
        var trace = test.First.TraceNumber;
        test.First.TraceNumber = "none";
        var file = AchReturnFiles.Build(line);
        var item = Assert.Single((await test.ImportAsync(file)).Items);
        test.First.TraceNumber = trace;
        item.ReceivedUtc = test.First.CreatedUtc.AddDays(-1);

        // Act: the same file, then a line the bank sent about the payment itself.
        var same = await test.ImportAsync(file, applyNotices: true);
        var (returned, number, status) = (test.Handler.Returned.Count, await test.NumberOfAsync(test.FirstAccount), item.Status);
        var own = await test.ImportAsync(AchReturnFiles.Build(isNotice ? line with { CorrectedData = "987654320" } : line with { BankTrace = OtherTrace }), applyNotices: true);

        // Assert
        Assert.Equal((0, 0), (same.Returned, same.Corrected));
        Assert.Equal((0, "123456789", AchReturnItemStatus.Unmatched), (returned, number, status));
        Assert.Equal(isNotice ? (0, 1) : (1, 0), (own.Returned, own.Corrected));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReturnWithATraceNumberOfItsOwn_IsNotTheOneSomeoneAnswered(bool withoutAccess)
    {
        // Arrange: someone said that the payment was not returned.
        var test = await AchReturnTest.CreateAsync();
        var line = AchReturnFiles.Return(test.First, "R01");
        await AnswerAsync(test, line);

        // Act
        var access = withoutAccess ? new SourceAccessFilter([AchReturnTest.Source], []) : null;
        var result = await test.ImportAsync(AchReturnFiles.Build(line with { BankTrace = OtherTrace }), access: access);

        // Assert: the payment is returned, or waits for someone who may see it.
        string[] held = withoutAccess ? ["p1"] : [];
        Assert.Equal((withoutAccess ? 0 : 1, 0), (result.Returned, result.AlreadyImported));
        Assert.Equal(held, await HeldAsync(test, Assert.Single(result.Items)));
        Assert.Equal(withoutAccess ? null : "R01", test.First.ReturnCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReturnWithoutATraceNumberOfItsOwn_WaitsForAPerson_WhenThePaymentWasSentAfterTheAnswer(bool withoutAccess)
    {
        // Arrange: the answer was about a line for a file nobody had sent yet.
        var test = await AchReturnTest.CreateAsync(sent: false);
        var line = AchReturnFiles.Return(test.First, "R01");
        await AnswerAsync(test, line);
        test.Context.Banking.Now = test.Context.Banking.Now.AddHours(1);
        Assert.True((await test.Context.FileService.MarkTransmittedAsync(test.File.ItemId, "pat", TestContext.Current.CancellationToken)).Succeeded);
        test.Context.Banking.Now = test.Context.Banking.Now.AddDays(1);
        var file = AchReturnFiles.Build(line with { BankTrace = string.Empty });
        var access = withoutAccess ? new SourceAccessFilter([AchReturnTest.Source], []) : null;

        // Act
        var result = await test.ImportAsync(file, access: access);
        var again = await test.ImportAsync(file, access: access);

        // Assert
        var item = Assert.Single(result.Items);
        Assert.Equal((0, 0), (result.Returned, result.AlreadyImported));
        Assert.Equal(withoutAccess ? AchReturnItemStatus.Unmatched : AchReturnItemStatus.NeedsReview, item.Status);
        Assert.Equal(["p1"], await HeldAsync(test, item));
        Assert.Equal((0, 2), (again.Returned, test.Context.Items.Entries.Count));
        Assert.Empty(test.Handler.Returned);

        var applied = await test.Context.ReturnService.ApplyToPaymentAsync(item.ItemId, "p1", null, TestContext.Current.CancellationToken);
        Assert.True(applied.Succeeded, applied.Message);
    }

    [Fact]
    public async Task AReturnWithoutATraceNumberOfItsOwn_IsTheAnsweredOne_WhenThePaymentWasSentBeforeTheAnswer()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var line = AchReturnFiles.Return(test.First, "R01");
        test.Context.Banking.Now = test.Context.Banking.Now.AddDays(1);
        await AnswerAsync(test, line);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(line with { BankTrace = string.Empty }));

        // Assert
        Assert.Equal((0, 1), (result.Returned, result.AlreadyImported));
        Assert.Single(test.Context.Items.Entries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALineLikeAnEarlierOne_ForAFileNobodySent_WaitsForAPerson_AndCantBeTriedAgain(bool isNotice)
    {
        // Arrange: the bank sent the line before the payment was made, and the payment's file is not recorded as sent.
        var test = await AchReturnTest.CreateAsync(sent: false);
        var line = isNotice ? AchReturnFiles.Notice(test.First, "C01", "987654321") : AchReturnFiles.Return(test.First, "R01");
        var trace = test.First.TraceNumber;
        test.First.TraceNumber = "none";
        var earlier = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(line))).Items);
        test.First.TraceNumber = trace;
        earlier.ReceivedUtc = test.First.CreatedUtc.AddDays(-1);

        // Act: the same line without a trace number of its own, then the file is marked sent and the line is tried again.
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(line with { BankTrace = string.Empty }), applyNotices: true)).Items);
        var (note, canRetry) = (item.Note, item.CanRetry);

        Assert.True((await test.Context.FileService.MarkTransmittedAsync(test.File.ItemId, "pat", TestContext.Current.CancellationToken)).Succeeded);
        await test.Context.ReturnService.RetryAsync(item.ItemId, null, TestContext.Current.CancellationToken);

        // Assert: both reasons are told, and nothing happened to the payment or its account.
        Assert.False(canRetry);
        Assert.Contains("may be the earlier one", note, StringComparison.Ordinal);
        Assert.Contains(test.File.FileName, note, StringComparison.Ordinal);
        Assert.Equal(AchReturnItemStatus.NeedsReview, item.Status);
        Assert.Empty(test.Handler.Returned);
        Assert.Equal("123456789", await test.NumberOfAsync(test.FirstAccount));
    }

    // Imports the line and says that its payment was not returned.
    private static async Task AnswerAsync(AchReturnTest test, AchReturnFiles.Line line)
    {
        var known = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(line), access: new SourceAccessFilter([AchReturnTest.Source], []))).Items);
        var answer = await test.Context.ReturnService.ConfirmNotReturnedAsync(known.ItemId, ["p1"], "Another business", null, TestContext.Current.CancellationToken);

        Assert.True(answer.Succeeded, answer.Message);
        Assert.Equal(AchReturnItemStatus.Reviewed, known.Status);
    }

    private static async Task<IEnumerable<string>> HeldAsync(AchReturnTest test, AchReturnItem item)
        => (await test.Context.ReturnService.ListHeldPaymentsAsync(item.ItemId, null, TestContext.Current.CancellationToken)).Select(payment => payment.OwnerId);
}
