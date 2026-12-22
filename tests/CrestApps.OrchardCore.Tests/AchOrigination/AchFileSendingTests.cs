using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// A file that may have left the site moves only by what the bank sends back or a person says, so nothing is paid twice.
/// </summary>
public sealed class AchFileSendingTests
{
    // Just over the time a run may take to send a file.
    private static readonly TimeSpan _afterSending = AchFileStatuses.SendingTime.Add(TimeSpan.FromMinutes(1));

    [Theory]
    [InlineData("R01", null)]
    [InlineData("C01", "987654321")]
    [InlineData("R61", null)]
    public async Task AFileTheBankAnswered_CountsAsSent_AndIsNeverSentReopenedOrRejected(string code, string correctedData)
    {
        // Arrange: downloaded and uploaded by hand, and nobody marked it sent.
        var transport = new StubAchFileTransport();
        var (context, file) = await CreateAsync(transport);
        await context.FileService.DownloadAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Act
        await AnswerAsync(context, code, correctedData);
        await AnswerAsync(context, code, correctedData);
        var results = new[]
        {
            await context.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken),
            await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken),
            await context.FileService.ReopenAsync(file.ItemId, TestContext.Current.CancellationToken),
            await context.FileService.RejectAsync(file.ItemId, "Not processed", notProcessed: true, TestContext.Current.CancellationToken),
        };

        // Assert
        Assert.All(results, result => Assert.False(result.Succeeded));
        Assert.Equal(0, transport.Calls);
        Assert.Equal((AchFileStatus.Transmitted, context.Banking.Now, context.Banking.Now), (file.Status, file.ProcessedUtc, file.TransmittedUtc));
        Assert.Single(context.Observer.Files, AchFileChangeKind.Transmitted);
    }

    [Fact]
    public async Task AFileTheBankAnsweredWhileItWasBeingSent_StaysSent_AndTheSenderEndsWithoutAnError()
    {
        // Arrange
        var (context, file) = await CreateAsync();
        var claim = await context.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken);
        var claimToken = claim.File.ClaimToken;

        // Act
        await AnswerAsync(context, "R01");
        context.Banking.Now += _afterSending;
        var reopened = await context.FileService.ReopenAsync(file.ItemId, TestContext.Current.CancellationToken);
        var completed = await context.FileService.CompleteClaimAsync(file.ItemId, claimToken, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(reopened.Succeeded);
        Assert.True(completed.Succeeded, completed.Message);
        Assert.Equal((AchFileStatus.Transmitted, null), (file.Status, file.ClaimToken));
        Assert.Single(context.Observer.Files, AchFileChangeKind.Transmitted);
    }

    [Theory]
    [InlineData("R01", null)]
    [InlineData("R61", null)]
    [InlineData("C01", "987654321")]
    public async Task AFileNobodySent_IsNotSentByTheSite_WhileALineThatFitsItWaits_UntilAPersonAnswersTheLine(string code, string correctedData)
    {
        // Arrange: the bank answers about a file that is not recorded as sent.
        var transport = new StubAchFileTransport();
        var (context, file) = await CreateAsync(transport);
        await AnswerAsync(context, code, correctedData);

        // Act
        var claimed = await context.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken);
        var sent = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);
        var status = file.Status;
        await context.ReturnService.ReviewAsync(Assert.Single(context.Items.Entries).ItemId, "Another business", SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        var after = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.All(new[] { claimed, sent }, result => Assert.False(result.Succeeded));
        Assert.Contains("ACH returns", sent.Message, StringComparison.Ordinal);
        Assert.Equal(AchFileStatus.Created, status);
        Assert.True(after.Succeeded, after.Message);
        Assert.Equal((AchFileStatus.Transmitted, 1), (file.Status, transport.Calls));
    }

    [Theory]
    [InlineData("R01", false)]
    [InlineData("R01", true)]
    [InlineData("R61", false)]
    [InlineData("R61", true)]
    [InlineData("C01", false)]
    [InlineData("C01", true)]
    public async Task AFileNobodySent_IsNotSentByTheSite_WhileALineWithoutAPaymentCanBeAboutIt_UntilSomeoneWhoSeesThePaymentAnswers(string code, bool reviewed)
    {
        // Arrange: the person who imports the bank's answer may not see the payment, and may close the line.
        var transport = new StubAchFileTransport();
        var test = await AchReturnTest.CreateAsync(transport: transport, sent: false);
        var stranger = new SourceAccessFilter([AchReturnTest.Source], []);
        var isNotice = code == "C01";
        var content = AchReturnFiles.Build(isNotice ? AchReturnFiles.Notice(test.First, code, "987654321") : AchReturnFiles.Return(test.First, code));
        var item = Assert.Single((await test.ImportAsync(content, access: stranger)).Items);

        if (reviewed)
        {
            Assert.True(await test.Context.ReturnService.ReviewAsync(item.ItemId, "Not ours", stranger, TestContext.Current.CancellationToken));
        }

        // Act
        var claimed = await test.Context.FileService.ClaimAsync(test.File.ItemId, "Nightly", TestContext.Current.CancellationToken);
        var sent = await test.Context.FileService.TransmitAsync(test.File.ItemId, TestContext.Current.CancellationToken);
        var (status, calls) = (test.File.Status, transport.Calls);

        if (isNotice)
        {
            await test.ImportAsync(content);
            Assert.True(await test.Context.ReturnService.ReviewAsync(item.ItemId, "Another business", null, TestContext.Current.CancellationToken));
        }
        else
        {
            var answer = await test.Context.ReturnService.ConfirmNotReturnedAsync(item.ItemId, ["p1"], "Another business", null, TestContext.Current.CancellationToken);

            Assert.True(answer.Succeeded, answer.Message);
        }

        var after = await test.Context.FileService.TransmitAsync(test.File.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.All(new[] { claimed, sent }, result => Assert.False(result.Succeeded));
        Assert.Contains("ACH returns", sent.Message, StringComparison.Ordinal);
        Assert.Equal((AchFileStatus.Created, 0), (status, calls));
        Assert.True(after.Succeeded, after.Message);
        Assert.Equal(1, transport.Calls);
    }

    [Theory]
    [InlineData("other way")]
    [InlineData("older")]
    public async Task ALineThatCannotBeAboutAPaymentOfTheFile_DoesNotKeepItFromBeingSent(string reason)
    {
        // Arrange
        var transport = new StubAchFileTransport();
        var test = await AchReturnTest.CreateAsync(transport: transport, sent: false);
        var line = AchReturnFiles.Return(test.First, "R01") with { IsDebit = reason == "other way" };
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(line), access: new SourceAccessFilter([AchReturnTest.Source], []))).Items);

        if (reason == "older")
        {
            item.ReceivedUtc = test.First.CreatedUtc.AddDays(-1);
        }

        // Act
        var sent = await test.Context.FileService.TransmitAsync(test.File.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(sent.Succeeded, sent.Message);
        Assert.Equal(1, transport.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileALineWaitsFor_CanBeMarkedSentOrRejected(bool reject)
    {
        // Arrange
        var (context, file) = await CreateAsync();
        await AnswerAsync(context, "R01");

        // Act
        var result = reject
            ? await context.FileService.RejectAsync(file.ItemId, "Never sent", cancellationToken: TestContext.Current.CancellationToken)
            : await context.FileService.MarkTransmittedAsync(file.ItemId, "pat", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(reject ? AchFileStatus.Rejected : AchFileStatus.Transmitted, file.Status);
    }

    [Fact]
    public async Task AnAnswerThatFitsTwoPayments_ProvesNothingAboutTheFile_AlsoAfterAPersonReviewedIt()
    {
        // Arrange: which payment the bank means is not known, so it says nothing about either one's file.
        var (context, file) = await CreateAsync(payments: 2);
        context.Entries.Entries[1].TraceNumber = context.Entries.Entries[0].TraceNumber;
        await AnswerAsync(context, "R01");
        var status = file.Status;

        // Act
        await context.ReturnService.ReviewAsync(Assert.Single(context.Items.Entries).ItemId, "Asked the bank", SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        var claimed = await context.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((AchFileStatus.Created, null), (status, file.ProcessedUtc));
        Assert.Equal((AchReturnItemStatus.Reviewed, null), (context.Items.Entries[0].Status, context.Items.Entries[0].FileId));
        Assert.True(claimed.Succeeded, claimed.Message);
        Assert.Equal(AchFileStatus.Transmitting, file.Status);
    }

    [Fact]
    public async Task ADownloadedFile_WaitsUntilAPersonSaysItWasNotUploaded()
    {
        // Arrange
        var transport = new StubAchFileTransport();
        var (context, file) = await CreateAsync(transport);

        // Act
        var content = await context.FileService.DownloadAsync(file.ItemId, TestContext.Current.CancellationToken);
        var downloadedUtc = file.DownloadedUtc;
        var claimed = await context.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken);
        var sent = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);
        var rejected = await context.FileService.RejectAsync(file.ItemId, "Not sent", cancellationToken: TestContext.Current.CancellationToken);
        var callsBefore = transport.Calls;
        var confirmed = await context.FileService.ConfirmNotUploadedAsync(file.ItemId, TestContext.Current.CancellationToken);
        var sentAfter = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(content);
        Assert.Equal(context.Banking.Now, downloadedUtc);
        Assert.All(new[] { claimed, sent, rejected }, result => Assert.False(result.Succeeded));
        Assert.Contains("may be at the bank", sent.Message, StringComparison.Ordinal);
        Assert.Contains("Ask the bank", rejected.Message, StringComparison.Ordinal);
        Assert.Equal((0, 1), (callsBefore, transport.Calls));
        Assert.True(confirmed.Succeeded, confirmed.Message);
        Assert.True(sentAfter.Succeeded, sentAfter.Message);
        Assert.Single(context.Observer.Files, AchFileChangeKind.NotUploaded);
    }

    [Fact]
    public async Task ADownloadedFile_CanBeMarkedSentOrRejectedWithTheBanksWord()
    {
        // Arrange
        var (context, first) = await CreateAsync();
        var (other, second) = await CreateAsync();
        await context.FileService.DownloadAsync(first.ItemId, TestContext.Current.CancellationToken);
        await other.FileService.DownloadAsync(second.ItemId, TestContext.Current.CancellationToken);

        // Act
        var marked = await context.FileService.MarkTransmittedAsync(first.ItemId, "pat", TestContext.Current.CancellationToken);
        var tooLate = await context.FileService.ConfirmNotUploadedAsync(first.ItemId, TestContext.Current.CancellationToken);
        var rejected = await other.FileService.RejectAsync(second.ItemId, "The bank has not got it", notProcessed: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(marked.Succeeded, marked.Message);
        Assert.False(tooLate.Succeeded);
        Assert.Equal(AchFileStatus.Transmitted, first.Status);
        Assert.True(rejected.Succeeded, rejected.Message);
    }

    [Fact]
    public async Task AFileBeingSent_IsNotReopenedOrRejected_UntilTheTimeToSendItHasPassed()
    {
        // Arrange
        var (context, file) = await CreateAsync();
        await context.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken);

        // Act
        context.Banking.Now = context.Banking.Now.AddMinutes(29);
        var reopenedEarly = await context.FileService.ReopenAsync(file.ItemId, TestContext.Current.CancellationToken);
        var rejectedEarly = await context.FileService.RejectAsync(file.ItemId, "Not sent", notProcessed: true, TestContext.Current.CancellationToken);
        var statusBefore = file.Status;
        context.Banking.Now = context.Banking.Now.AddMinutes(2);
        var reopened = await context.FileService.ReopenAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.All(new[] { reopenedEarly, rejectedEarly }, result => Assert.Contains("being sent now", result.Message, StringComparison.Ordinal));
        Assert.Equal(AchFileStatus.Transmitting, statusBefore);
        Assert.True(reopened.Succeeded, reopened.Message);
    }

    [Fact]
    public async Task CompleteClaimAsync_ByASenderThatLostTheFile_IsAnError_AndChangesNothing()
    {
        // Arrange: the first run took too long, and the second has the file now.
        var (context, file) = await CreateAsync();
        var first = (await context.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken)).File.ClaimToken;
        context.Banking.Now += _afterSending;
        await context.FileService.ReopenAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Act
        var whileWaiting = await context.FileService.CompleteClaimAsync(file.ItemId, first, TestContext.Current.CancellationToken);
        var second = (await context.FileService.ClaimAsync(file.ItemId, "Hourly", TestContext.Current.CancellationToken)).File.ClaimToken;
        var whileTaken = await context.FileService.CompleteClaimAsync(file.ItemId, first, TestContext.Current.CancellationToken);
        var (status, by) = (file.Status, file.TransmittedBy);
        var held = await context.FileService.CompleteClaimAsync(file.ItemId, second, TestContext.Current.CancellationToken);
        var twice = await context.FileService.CompleteClaimAsync(file.ItemId, second, TestContext.Current.CancellationToken);
        var without = await context.FileService.CompleteClaimAsync(file.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual(first, second);
        Assert.All(new[] { whileWaiting, whileTaken, twice, without }, result =>
        {
            Assert.False(result.Succeeded);
            Assert.False(string.IsNullOrEmpty(result.Message));
        });
        Assert.Equal((AchFileStatus.Transmitting, "Hourly"), (status, by));
        Assert.True(held.Succeeded, held.Message);
        Assert.Equal((AchFileStatus.Transmitted, "Hourly"), (file.Status, file.TransmittedBy));
    }

    [Fact]
    public async Task AFileWhoseArrivalDayHasPassed_IsNotSent()
    {
        // Arrange: the arrival day is the 16th.
        var transport = new StubAchFileTransport();
        var (context, file) = await CreateAsync(transport);
        context.Banking.Now = new DateTime(2026, 11, 16, 23, 0, 0, DateTimeKind.Utc);
        var onTheDay = await context.FileService.CheckSendAsync(file, TestContext.Current.CancellationToken);
        context.Banking.Now = new DateTime(2026, 11, 17, 1, 0, 0, DateTimeKind.Utc);

        // Act
        var claimed = await context.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken);
        var sent = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(onTheDay);
        Assert.All(new[] { claimed, sent }, result => Assert.Contains("has passed", result.Message, StringComparison.Ordinal));
        Assert.Equal((0, AchFileStatus.Created), (transport.Calls, file.Status));
    }

    [Fact]
    public async Task AFileTheBankTook_IsRecordedAsSent_ThoughThePersonLeftThePage()
    {
        // Arrange
        using var left = new CancellationTokenSource();
        var transport = new StubAchFileTransport { OnSent = left.CancelAsync };
        var (context, file) = await CreateAsync(transport);

        // Act
        var result = await context.FileService.TransmitAsync(file.ItemId, left.Token);

        // Assert
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal((AchFileStatus.Transmitted, "REF-1"), (file.Status, file.TransportReference));
    }

    [Fact]
    public async Task AFileWhoseSendingFailed_CanBeSettledByAPersonAtOnce()
    {
        // Arrange: nothing sends it any more, so there is nothing to wait for.
        var transport = new StubAchFileTransport { Failure = new IOException("The connection was reset.") };
        var (context, file) = await CreateAsync(transport);
        await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Act
        var rejected = await context.FileService.RejectAsync(file.ItemId, "The bank has not got it", notProcessed: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(rejected.Succeeded, rejected.Message);
        Assert.Equal(AchFileStatus.Rejected, file.Status);
    }

    private static Task<AchReturnImportResult> AnswerAsync(AchOriginationTestContext context, string code, string correctedData = null)
        => context.ReturnService.ImportAsync(new AchReturnImportRequest
        {
            Content = AchReturnFiles.Build(new AchReturnFiles.Line(context.Entries.Entries[0].TraceNumber, code, correctedData is null ? 1000 : 0, CorrectedData: correctedData)),
        }, TestContext.Current.CancellationToken);

    private static async Task<(AchOriginationTestContext Context, AchOriginatedFile File)> CreateAsync(StubAchFileTransport transport = null, int payments = 1)
    {
        var context = new AchOriginationTestContext();

        context.Handlers.Add(new RecordingAchEntryHandler());

        if (transport is not null)
        {
            context.Transports.Add(transport);
        }

        var profile = await context.OriginatorAsync(change: profile => profile.TransportName = transport?.Name);
        var account = await context.AccountAsync();
        var entries = Enumerable.Range(1, payments).Select(number => AchOriginationTestContext.Entry(account, "p" + number, 10m)).ToArray();
        var result = await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-1", entries), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return (context, result.File);
    }
}
