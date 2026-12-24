using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The registry of ACH files: a file is made once and sent once, each bank tells the files and entries of a day apart,
/// and a file over the originator's limits is not made.
/// </summary>
public sealed class AchFileServiceTests
{
    private const string AccountNumber = "987656789";

    [Fact]
    public async Task CreateAsync_RecordsTheFileAndItsEntries_WithoutAFullAccountNumber()
    {
        // Arrange
        var (context, profile, account) = await CreateAsync();

        // Act
        var result = await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(account, "p1", 1250.50m), AchOriginationTestContext.Entry(account, "p2", 20m)), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        var file = Assert.Single(context.Files.Entries);
        Assert.Equal((AchFileStatus.Created, "A", 2, 1270.50m, 0m), (file.Status, file.FileIdModifier, file.EntryCount, file.TotalCredits, file.TotalDebits));
        Assert.Equal((profile.ItemId, "0004200004"), (file.ProfileId, file.EntryHash));
        Assert.Equal(64, file.ContentHash.Length);
        Assert.Equal(result.Content, context.Contents.Contents[file.ItemId]);
        Assert.Contains(AccountNumber, Encoding.ASCII.GetString(result.Content), StringComparison.Ordinal);
        Assert.Equal(["p1", "p2"], context.Entries.Entries.Select(entry => entry.OwnerId));
        Assert.Equal(["021000020000001", "021000020000002"], context.Entries.Entries.Select(entry => entry.TraceNumber));

        var stored = JsonSerializer.Serialize(file) + JsonSerializer.Serialize(context.Entries.Entries);

        Assert.DoesNotContain(AccountNumber, stored, StringComparison.Ordinal);
        Assert.Contains("6789", stored, StringComparison.Ordinal);
        Assert.Equal([AchFileChangeKind.Created], context.Observer.Files);
    }

    [Fact]
    public async Task CreateAsync_ForTheSameGroupAgain_GivesTheSameFile_AndUsesNoNewTraceNumber()
    {
        // Arrange
        var (context, profile, account) = await CreateAsync();
        AchFileCreateRequest Request() => AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(account, "p1", 10m));
        var first = await context.FileService.CreateAsync(Request(), TestContext.Current.CancellationToken);

        // Act
        var second = await context.FileService.CreateAsync(Request(), TestContext.Current.CancellationToken);
        var changed = await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(account, "p1", 11m)), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(second.Succeeded);
        Assert.True(second.AlreadyExisted);
        Assert.Equal(first.File.ItemId, second.File.ItemId);
        Assert.Equal(first.Content, second.Content);
        Assert.Equal(first.TraceNumbers, second.TraceNumbers);
        Assert.False(changed.Succeeded);
        Assert.Single(context.Files.Entries);
        Assert.Single(context.Entries.Entries);
        Assert.Equal(1, await context.Numbers.GetLastAsync("Disbursements:Trace:02100002", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateAsync_WithAPaymentThatIsInAnotherFile_IsRefused_UntilThatFileIsRejected()
    {
        // Arrange
        var (context, profile, account) = await CreateAsync();
        AchFileCreateRequest Request(string group) => AchOriginationTestContext.Request(profile, group, AchOriginationTestContext.Entry(account, "p1", 10m));
        var first = await context.FileService.CreateAsync(Request("group-1"), TestContext.Current.CancellationToken);

        // Act
        var twice = await context.FileService.CreateAsync(Request("group-2"), TestContext.Current.CancellationToken);
        await context.FileService.RejectAsync(first.File.ItemId, "The bank refused it", cancellationToken: TestContext.Current.CancellationToken);
        var again = await context.FileService.CreateAsync(Request("group-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("never sent twice", Assert.Single(twice.Errors), StringComparison.Ordinal);
        Assert.True(again.Succeeded, string.Join(" ", again.Errors));
        Assert.NotEqual(first.File.ItemId, again.File.ItemId);
        Assert.Equal("B", again.File.FileIdModifier);
        Assert.Equal("021000020000002", again.TraceNumbers["p1"]);
        Assert.Equal(["p1"], Assert.IsType<RecordingAchEntryHandler>(Assert.Single(context.Handlers)).Rejected);
    }

    [Fact]
    public async Task CreateAsync_TellsTheFilesOfADayApart_StopsAfterTheLastModifier_AndStartsOverTheNextDay()
    {
        // Arrange
        var (context, profile, account) = await CreateAsync();
        Task<AchFileCreateResult> MakeAsync(int number) => context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-" + number, AchOriginationTestContext.Entry(account, "p" + number, 10m)), TestContext.Current.CancellationToken);

        // Act
        var modifiers = new List<string>();

        for (var number = 1; number <= 36; number++)
        {
            modifiers.Add((await MakeAsync(number)).File.FileIdModifier);
        }

        var tooMany = await MakeAsync(37);
        context.Banking.Now = context.Banking.Now.AddDays(1);
        var nextDay = await MakeAsync(38);

        // Assert
        Assert.Equal("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789", string.Concat(modifiers));
        Assert.Contains("36", Assert.Single(tooMany.Errors), StringComparison.Ordinal);
        Assert.Equal("A", nextDay.File.FileIdModifier);
    }

    [Fact]
    public async Task CreateAsync_CountsTheFilesOfTheDayMadeBeforeFilesWereRecorded()
    {
        // Arrange
        var (context, profile, account) = await CreateAsync();
        var request = AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(account, "p1", 10m));
        request.KnownFilesToday = 2;

        // Act
        var result = await context.FileService.CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("C", result.File.FileIdModifier);
    }

    [Fact]
    public async Task CreateAsync_ForTwoOriginatorsOfOneBank_AndForDebits_NeverRepeatsATraceNumber()
    {
        // Arrange
        var (context, profile, account) = await CreateAsync();
        var second = await context.OriginatorAsync(await context.Banking.CreateAsync("900000002", name: "Collections"), offset: true, change: other => other.ImmediateOrigin = "2123456789");

        // Act
        await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(account, "p1", 10m)), TestContext.Current.CancellationToken);
        var debits = await context.FileService.CreateAsync(AchOriginationTestContext.Request(second, "group-2", AchOriginationTestContext.Entry(account, "p2", 20m, debit: true)), TestContext.Current.CancellationToken);
        await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-3", AchOriginationTestContext.Entry(account, "p3", 30m)), TestContext.Current.CancellationToken);

        // Assert: the offset of the debit file took the third number.
        Assert.Equal((0m, 20m), (debits.File.TotalCredits, debits.File.TotalDebits));
        Assert.Equal(["021000020000001", "021000020000002", "021000020000004"], context.Entries.Entries.Select(entry => entry.TraceNumber));
    }

    [Theory]
    [InlineData("MaxFileCredits", false, "one file")]
    [InlineData("MaxFileDebits", true, "one file")]
    [InlineData("MaxDayCredits", false, "a day")]
    [InlineData("MaxDayDebits", true, "a day")]
    public async Task CreateAsync_OverALimit_IsRefused_AndRejectedFilesDoNotCount(string limit, bool debit, string expected)
    {
        // Arrange
        var (context, profile, account) = await CreateAsync(change: profile =>
        {
            profile.MaxFileCredits = limit == "MaxFileCredits" ? 100m : null;
            profile.MaxFileDebits = limit == "MaxFileDebits" ? 100m : null;
            profile.MaxDayCredits = limit == "MaxDayCredits" ? 100m : null;
            profile.MaxDayDebits = limit == "MaxDayDebits" ? 100m : null;
        });
        var isDay = limit.StartsWith("MaxDay", StringComparison.Ordinal);
        Task<AchFileCreateResult> MakeAsync(string id, decimal amount) => context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, id, AchOriginationTestContext.Entry(account, id, amount, debit)), TestContext.Current.CancellationToken);

        // Act
        var first = await MakeAsync("p1", isDay ? 60m : 100m);
        var over = await MakeAsync("p2", isDay ? 40.01m : 100.01m);
        await context.FileService.RejectAsync(first.File.ItemId, "Not sent", cancellationToken: TestContext.Current.CancellationToken);
        var afterReject = await MakeAsync("p3", 100m);

        // Assert
        Assert.True(first.Succeeded, string.Join(" ", first.Errors));
        Assert.Contains(expected, Assert.Single(over.Errors), StringComparison.Ordinal);
        Assert.True(afterReject.Succeeded, string.Join(" ", afterReject.Errors));
    }

    [Theory]
    [InlineData("2026-11-13", false, "in the past")]
    [InlineData("2026-11-22", false, "Banks are closed")]
    [InlineData("2026-11-21", false, "Banks are closed")]
    [InlineData("2026-11-26", false, "Banks are closed")]
    [InlineData("2026-11-16", false, "same-day")]
    [InlineData("2026-11-16", true, null)]
    [InlineData("2026-11-17", false, null)]
    public async Task CreateAsync_ChecksTheDayTheMoneyArrives(string date, bool allowSameDay, string refusal)
    {
        // Arrange: a Monday morning.
        var (context, profile, account) = await CreateAsync(change: profile => profile.AllowSameDay = allowSameDay);
        context.Banking.Now = new DateTime(2026, 11, 16, 15, 0, 0, DateTimeKind.Utc);
        var request = AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(account, "p1", 10m));
        request.Batches[0].EffectiveDate = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var result = await context.FileService.CreateAsync(request, TestContext.Current.CancellationToken);
        var early = await context.FileService.CheckArrivalDateAsync(profile, request.Batches[0].EffectiveDate, TestContext.Current.CancellationToken);

        // Assert
        if (refusal is null)
        {
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
            Assert.Null(early);

            return;
        }

        Assert.Contains(refusal, Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Equal(result.Errors[0], early);
        Assert.Empty(context.Files.Entries);
    }

    [Fact]
    public async Task CreateAsync_WithASameDayEntryOverTheSettingsLimit_IsRefused()
    {
        // Arrange
        var (context, profile, account) = await CreateAsync(change: profile => profile.AllowSameDay = true);
        context.Banking.Now = new DateTime(2026, 11, 16, 15, 0, 0, DateTimeKind.Utc);
        context.Settings.SameDayEntryLimit = 500m;

        // Act
        var result = await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(account, "p1", 500.01m)), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("same-day limit", Assert.Single(result.Errors), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1.005)]
    public async Task CreateAsync_WithAnAmountABankFileCannotCarry_IsRefused(decimal amount)
    {
        // Arrange
        var (context, profile, account) = await CreateAsync();

        // Act
        var result = await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(account, "p1", amount)), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(context.Files.Entries);
        Assert.Null(await context.Numbers.GetLastAsync("Disbursements:Trace:02100002", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateAsync_ToAnAccountNoLongerVerified_OrWithAWrongRoutingNumber_IsRefused_AndNeverShowsTheAccountNumber()
    {
        // Arrange
        var (context, profile, account) = await CreateAsync();
        var closed = await context.AccountAsync("5550001112222", "lee");
        await context.Banking.Service.ChangeStatusAsync(closed, BankAccountStatus.Closed, "Closed", cancellationToken: TestContext.Current.CancellationToken);
        account.RoutingNumber = "021000022";

        // Act
        var result = await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(account, "p1", 1m), AchOriginationTestContext.Entry(closed, "p2", 1m)), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, result.Errors.Count);
        Assert.Contains("routing number", result.Errors[0], StringComparison.Ordinal);
        Assert.Contains("no longer verified", result.Errors[1], StringComparison.Ordinal);
        Assert.DoesNotContain(result.Errors, error => error.Contains(AccountNumber, StringComparison.Ordinal) || error.Contains("5550001112222", StringComparison.Ordinal));
        Assert.DoesNotContain(context.Logger.Entries, entry => entry.Message.Contains(AccountNumber, StringComparison.Ordinal));
    }

    [Fact]
    public async Task MarkTransmittedAsync_Twice_RecordsItOnce()
    {
        // Arrange
        var (context, file) = await CreateFileAsync();

        // Act
        var first = await context.FileService.MarkTransmittedAsync(file.ItemId, "pat", TestContext.Current.CancellationToken);
        var sentUtc = file.TransmittedUtc;
        context.Banking.Now = context.Banking.Now.AddHours(1);
        var second = await context.FileService.MarkTransmittedAsync(file.ItemId, "lee", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Assert.Contains("already sent", second.Message, StringComparison.Ordinal);
        Assert.Equal((AchFileStatus.Transmitted, "pat", sentUtc), (file.Status, file.TransmittedBy, file.TransmittedUtc));
        Assert.Single(context.Observer.Files, AchFileChangeKind.Transmitted);
    }

    [Fact]
    public async Task TransmitAsync_ByHand_NeverCountsAsSent()
    {
        // Arrange
        var (context, file) = await CreateFileAsync();

        // Act
        var result = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("mark it sent", result.Message, StringComparison.Ordinal);
        Assert.Equal(AchFileStatus.Created, file.Status);
        Assert.Null(file.TransmittedUtc);
        Assert.DoesNotContain(AchFileChangeKind.Transmitted, context.Observer.Files);
    }

    [Fact]
    public async Task TransmitAsync_ByTwoPeopleAtOnce_SendsTheFileOnce()
    {
        // Arrange
        var transport = new StubAchFileTransport { Delay = TimeSpan.FromMilliseconds(100) };
        var (context, file) = await CreateFileAsync(transport);

        // Act
        var results = await Task.WhenAll(
            context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken),
            context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(1, transport.Calls);
        Assert.Single(results, result => result.Succeeded);
        Assert.Equal((AchFileStatus.Transmitted, "REF-1", "Bank connection"), (file.Status, file.TransportReference, file.TransmittedBy));
        Assert.Single(context.Observer.Files, AchFileChangeKind.Transmitted);
    }

    [Fact]
    public async Task TransmitAsync_ThatFailsHalfway_IsNeverSentAgainByItself()
    {
        // Arrange
        var transport = new StubAchFileTransport { Failure = new IOException("The connection was reset.") };
        var (context, file) = await CreateFileAsync(transport);

        // Act
        var failed = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);
        transport.Failure = null;
        var again = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);
        var checkedByAPerson = await context.FileService.MarkTransmittedAsync(file.ItemId, "pat", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(failed.Succeeded);
        Assert.False(again.Succeeded);
        Assert.Contains("Check with the bank", again.Message, StringComparison.Ordinal);
        Assert.Equal(1, transport.Calls);
        Assert.True(checkedByAPerson.Succeeded);
    }

    [Fact]
    public async Task TransmitAsync_ATransportThatTimesOut_IsToldLikeAnyFailure_AndLogged()
    {
        // Arrange: a request that times out throws the exception of a cancelled one.
        var transport = new StubAchFileTransport { Failure = new TaskCanceledException("The request timed out.", new TimeoutException()) };
        var (context, file) = await CreateFileAsync(transport);

        // Act
        var result = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("Check with the bank", result.Message, StringComparison.Ordinal);
        Assert.Equal(AchFileStatus.Transmitting, file.Status);
        Assert.Contains(context.Logger.At(Microsoft.Extensions.Logging.LogLevel.Error), message => message.Contains(file.ItemId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TransmitAsync_TellsTheTransportWhoseFileItIs()
    {
        // Arrange
        var transport = new StubAchFileTransport();
        var (context, file) = await CreateFileAsync(transport);

        // Act
        await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        var originator = Assert.Single(transport.Originators);
        Assert.Equal((file.ProfileId, "1123456789", "021000021"), (originator.Id, originator.ImmediateOrigin, originator.ImmediateDestination));
    }

    [Fact]
    public async Task ClaimAsync_ByTwoAtOnce_GivesTheFileToOne_AndNoOneSendsItAfter()
    {
        // Arrange
        var transport = new StubAchFileTransport();
        var (context, file) = await CreateFileAsync(transport);

        // Act
        var claims = await Task.WhenAll(
            context.FileService.ClaimAsync(file.ItemId, "Nightly", TestContext.Current.CancellationToken),
            context.FileService.ClaimAsync(file.ItemId, "Hourly", TestContext.Current.CancellationToken));
        var sent = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(claims, claim => claim.Succeeded);
        Assert.False(sent.Succeeded);
        Assert.Equal(0, transport.Calls);
        Assert.Equal((AchFileStatus.Transmitting, context.Banking.Now), (file.Status, file.TransmissionStartedUtc));
        Assert.Contains(file.TransmittedBy, new[] { "Nightly", "Hourly" });
    }

    [Fact]
    public async Task ReopenAsync_LetsOnlyAFileThatWasBeingSentGoOutAgain()
    {
        // Arrange
        var transport = new StubAchFileTransport { Failure = new IOException("The connection was reset.") };
        var (context, file) = await CreateFileAsync(transport);

        // Act
        var tooEarly = await context.FileService.ReopenAsync(file.ItemId, TestContext.Current.CancellationToken);
        await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);
        var reopened = await context.FileService.ReopenAsync(file.ItemId, TestContext.Current.CancellationToken);
        var (status, startedUtc, by) = (file.Status, file.TransmissionStartedUtc, file.TransmittedBy);
        transport.Failure = null;
        var sent = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);
        var tooLate = await context.FileService.ReopenAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(tooEarly.Succeeded);
        Assert.True(reopened.Succeeded, reopened.Message);
        Assert.Equal((AchFileStatus.Created, null, null), (status, startedUtc, by));
        Assert.True(sent.Succeeded, sent.Message);
        Assert.False(tooLate.Succeeded);
        Assert.Single(context.Observer.Files, AchFileChangeKind.Reopened);
    }

    [Fact]
    public async Task TransmitAsync_TheTransportRefuses_LeavesTheFileToSend()
    {
        // Arrange
        var transport = new StubAchFileTransport { Answer = new AchTransmissionResult { Status = AchTransmissionStatus.Failed, Errors = { "The folder is full." } } };
        var (context, file) = await CreateFileAsync(transport);

        // Act
        var result = await context.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("The folder is full.", result.Message, StringComparison.Ordinal);
        Assert.Equal(AchFileStatus.Created, file.Status);
    }

    [Fact]
    public async Task AcknowledgeAndReject_FollowTheOrderOfAFile()
    {
        // Arrange
        var (context, file) = await CreateFileAsync();

        // Act
        var early = await context.FileService.AcknowledgeAsync(file.ItemId, TestContext.Current.CancellationToken);
        await context.FileService.MarkTransmittedAsync(file.ItemId, cancellationToken: TestContext.Current.CancellationToken);
        var accepted = await context.FileService.AcknowledgeAsync(file.ItemId, TestContext.Current.CancellationToken);
        var withoutReason = await context.FileService.RejectAsync(file.ItemId, " ", notProcessed: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(early.Succeeded);
        Assert.True(accepted.Succeeded);
        Assert.False(withoutReason.Succeeded);
        Assert.Equal(AchFileStatus.Acknowledged, file.Status);
        Assert.All(context.Entries.Entries, entry => Assert.False(entry.IsRejected));
    }

    [Fact]
    public async Task RejectAsync_ASentFile_NeedsTheBanksWord()
    {
        // Arrange
        var (context, file) = await CreateFileAsync();
        await context.FileService.MarkTransmittedAsync(file.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var unconfirmed = await context.FileService.RejectAsync(file.ItemId, "Wrong company id", cancellationToken: TestContext.Current.CancellationToken);
        var statusBefore = file.Status;
        var confirmed = await context.FileService.RejectAsync(file.ItemId, "Wrong company id", notProcessed: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(unconfirmed.Succeeded);
        Assert.Contains("Ask the bank", unconfirmed.Message, StringComparison.Ordinal);
        Assert.Equal(AchFileStatus.Transmitted, statusBefore);
        Assert.True(confirmed.Succeeded, confirmed.Message);
        Assert.Equal(AchFileStatus.Rejected, file.Status);
    }

    [Theory]
    [InlineData("R01", null)]
    [InlineData("C01", "987654321")]
    [InlineData("R61", null)]
    public async Task RejectAsync_AFileTheBankAnswered_IsRefused(string code, string correctedData)
    {
        // Arrange: any answer about one of its payments proves that the bank processed the file.
        var (context, file) = await CreateFileAsync();
        var entry = Assert.Single(context.Entries.Entries);
        await context.FileService.MarkTransmittedAsync(file.ItemId, cancellationToken: TestContext.Current.CancellationToken);
        await context.ReturnService.ImportAsync(new AchReturnImportRequest { Content = AchReturnFiles.Build(new AchReturnFiles.Line(entry.TraceNumber, code, correctedData is null ? 1000 : 0, CorrectedData: correctedData)) }, TestContext.Current.CancellationToken);

        // Act
        var result = await context.FileService.RejectAsync(file.ItemId, "Not processed", notProcessed: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("processed the file", result.Message, StringComparison.Ordinal);
        Assert.Equal((AchFileStatus.Transmitted, false), (file.Status, entry.IsRejected));
        Assert.Empty(Assert.IsType<RecordingAchEntryHandler>(Assert.Single(context.Handlers)).Rejected);
    }

    [Fact]
    public async Task RejectAsync_WhileTheFeatureOfItsPaymentsIsOff_IsRefused()
    {
        // Arrange
        var (context, file) = await CreateFileAsync();
        context.Handlers.Clear();

        // Act
        var result = await context.FileService.RejectAsync(file.ItemId, "Never sent", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("is off", result.Message, StringComparison.Ordinal);
        Assert.Equal(AchFileStatus.Created, file.Status);
        Assert.False(Assert.Single(context.Entries.Entries).IsRejected);
    }

    [Fact]
    public async Task DownloadAsync_ARejectedFile_GivesNothing()
    {
        // Arrange
        var (context, file) = await CreateFileAsync();
        await context.FileService.RejectAsync(file.ItemId, "Never sent", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var content = await context.FileService.DownloadAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(content);
        Assert.DoesNotContain(AchFileChangeKind.Downloaded, context.Observer.Files);
    }

    [Fact]
    public async Task DownloadAsync_GivesTheFile_AndIsRecorded()
    {
        // Arrange
        var (context, file) = await CreateFileAsync();

        // Act
        var content = await context.FileService.DownloadAsync(file.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(context.Contents.Contents[file.ItemId], content);
        Assert.Contains(AchFileChangeKind.Downloaded, context.Observer.Files);
        Assert.Null(await context.FileService.DownloadAsync("unknown", TestContext.Current.CancellationToken));
    }

    private static async Task<(AchOriginationTestContext Context, AchOriginatorProfile Profile, BankAccount Account)> CreateAsync(Action<AchOriginatorProfile> change = null)
    {
        var context = new AchOriginationTestContext();

        context.Handlers.Add(new RecordingAchEntryHandler());

        return (context, await context.OriginatorAsync(change: change), await context.AccountAsync(AccountNumber));
    }

    private static async Task<(AchOriginationTestContext Context, AchOriginatedFile File)> CreateFileAsync(StubAchFileTransport transport = null)
    {
        var context = new AchOriginationTestContext();

        context.Handlers.Add(new RecordingAchEntryHandler());

        if (transport is not null)
        {
            context.Transports.Add(transport);
        }

        var profile = await context.OriginatorAsync(change: profile => profile.TransportName = transport?.Name);
        var result = await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(await context.AccountAsync(), "p1", 10m)), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return (context, result.File);
    }
}
