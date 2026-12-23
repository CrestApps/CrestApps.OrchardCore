using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// Returns and notices of change: each is applied once, to the entry and the account the bank means, and everything the
/// site can't be sure of waits for a person.
/// </summary>
public sealed class AchReturnServiceTests
{
    [Fact]
    public async Task ImportAsync_TheSameReturnsFileTwice_AppliesEachReturnOnce()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var file = AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01"));

        // Act
        var first = await test.ImportAsync(file);
        var second = await test.ImportAsync(file);

        // Assert
        Assert.Equal((1, 0), (first.Returned, first.AlreadyImported));
        Assert.Equal((0, 1), (second.Returned, second.AlreadyImported));
        Assert.Empty(second.Items);
        Assert.Equal([("p1", "R01")], test.Handler.Returned);
        Assert.Equal(("R01", null), (test.First.ReturnCode, test.Second.ReturnCode));
        Assert.Single(test.Context.Items.Entries);
        Assert.Single(test.Context.Observer.Items, change => change.IsNew);
    }

    [Fact]
    public async Task ImportAsync_AReturnThatIsTwiceInOneFile_AppliesItOnce()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var line = AchReturnFiles.Return(test.First, "R01");

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(line, line));

        // Assert
        Assert.Equal((1, 1), (result.Returned, result.AlreadyImported));
        Assert.Single(test.Handler.Returned);
    }

    [Fact]
    public async Task ImportAsync_ASecondReturnWithAnotherCode_WaitsForAPerson()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")));

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R10")));

        // Assert
        Assert.Equal((0, 1), (result.Returned, result.NeedsReview));
        Assert.Single(test.Handler.Returned);
        Assert.Equal("R01", test.First.ReturnCode);
    }

    [Fact]
    public async Task ImportAsync_AReturnThatNamesAnotherBankOrAmount_ChangesNoPayment()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var otherBank = new AchReturnFiles.Line(test.First.TraceNumber, "R01", 1000, "01100001");
        var otherAmount = new AchReturnFiles.Line(test.Second.TraceNumber, "R01", 9999);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(otherBank, otherAmount));

        // Assert
        Assert.Equal((0, 2), (result.Returned, result.NeedsReview));
        Assert.Contains("another bank", result.Items[0].Note, StringComparison.Ordinal);
        Assert.Contains("another amount", result.Items[1].Note, StringComparison.Ordinal);
        Assert.Empty(test.Handler.Returned);
        Assert.All(test.Context.Entries.Entries, entry => Assert.Null(entry.ReturnCode));
    }

    [Fact]
    public async Task ImportAsync_ATraceNumberTwoPaymentsHave_WaitsForAPerson()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        test.Second.TraceNumber = test.First.TraceNumber;

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")));

        // Assert
        Assert.Contains("More than one", Assert.Single(result.Items).Note, StringComparison.Ordinal);
        Assert.Empty(test.Handler.Returned);
    }

    [Theory]
    [InlineData("R61", AchReturnItemKind.DishonoredReturn)]
    [InlineData("R63", AchReturnItemKind.DishonoredReturn)]
    [InlineData("R66", AchReturnItemKind.DishonoredReturn)]
    [InlineData("R70", AchReturnItemKind.DishonoredReturn)]
    [InlineData("R71", AchReturnItemKind.ContestedReturn)]
    [InlineData("R79", AchReturnItemKind.ContestedReturn)]
    public async Task ImportAsync_ADishonoredOrContestedReturn_IsForAPersonAndClosesNoPayment(string code, AchReturnItemKind kind)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, code)));

        // Assert
        var item = Assert.Single(result.Items);
        Assert.Equal((kind, AchReturnItemStatus.NeedsReview), (item.Kind, item.Status));
        Assert.Equal(0, result.Returned);
        Assert.Empty(test.Handler.Returned);
        Assert.Null(test.First.ReturnCode);
        Assert.Null(test.First.ReturnedUtc);
    }

    [Fact]
    public async Task ImportAsync_AnUnknownTraceNumber_IsKept_AndAppliedWhenItMatchesLater()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var file = AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R03"));
        test.First.TraceNumber = "021000029999999";

        // Act
        var before = await test.ImportAsync(file);
        var stillUnknown = await test.ImportAsync(file);
        test.First.TraceNumber = before.Items[0].TraceNumber;
        var after = await test.ImportAsync(file);

        // Assert
        Assert.Equal((1, 1, 0), (before.Unmatched, stillUnknown.Unmatched, before.Returned));
        Assert.Equal((0, 1), (after.Unmatched, after.Returned));
        Assert.Equal(AchReturnItemStatus.Applied, Assert.Single(test.Context.Items.Entries).Status);
        Assert.Equal(2, test.Context.Observer.Items.Count);
    }

    [Fact]
    public async Task ImportAsync_AReturnOfAPaymentThePersonMayNotActOn_ReadsAsUnknown()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        test.First.SourceKind = "PayStatement";

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")), access: new SourceAccessFilter(["PayStatement"], []));

        // Assert
        Assert.Equal((0, 1), (result.Returned, result.Unmatched));
        Assert.Null(result.Items[0].Name);
        Assert.Empty(test.Handler.Returned);
    }

    [Fact]
    public async Task ImportAsync_AReturnForAFileMarkedNotSent_WaitsForAPerson()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync(sent: false);
        await test.Context.FileService.RejectAsync(test.First.FileId, "Never sent", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")));

        // Assert
        Assert.Equal(AchReturnItemStatus.NeedsReview, Assert.Single(result.Items).Status);
        Assert.Empty(test.Handler.Returned);
    }

    [Fact]
    public async Task ImportAsync_AReturnedDebit_ReachesItsOwner()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync(debit: true);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R10")));

        // Assert
        Assert.Equal((1, true), (result.Returned, result.Items[0].IsDebit));
        Assert.Equal([("p1", "R10")], test.Handler.Returned);
        Assert.False(string.IsNullOrEmpty(result.Items[0].Action));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportAsync_AnEntryThatGoesTheOtherWayThanThePayment_ChangesNothing_AndSaysSo(bool debit)
    {
        // Arrange: the same trace number, bank and amount, but the bank sends back a debit of a credit, or the reverse.
        var test = await AchReturnTest.CreateAsync(debit);
        var line = AchReturnFiles.Return(test.First, "R01") with { IsDebit = !debit };
        var notice = AchReturnFiles.Notice(test.First, "C01", "999888777") with { IsDebit = !debit };

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(line, notice), applyNotices: true);
        var own = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")));

        // Assert
        Assert.Equal((0, 0, 2), (result.Returned, result.Corrected, result.Unmatched));
        Assert.All(result.Problems, problem => Assert.Contains("goes the other way", problem, StringComparison.Ordinal));
        Assert.Equal(2, result.Problems.Count);
        Assert.Equal("123456789", await test.NumberOfAsync(test.FirstAccount));

        // The payment's own return, with the same code, still closes it.
        Assert.Equal(1, own.Returned);
        Assert.Equal([("p1", "R01")], test.Handler.Returned);
    }

    [Fact]
    public async Task ImportAsync_ABrokenFile_KeepsTheFirstHundredProblems_AndCountsTheRestEverywhere()
    {
        // Arrange: 250 lines too short to read, then a return this site did not send and one of a payment it did.
        var test = await AchReturnTest.CreateAsync();
        var broken = string.Join("\r\n", Enumerable.Repeat("799R01900000000000001", 250)) + "\r\n";
        var file = broken + AchReturnFiles.Build(
            new AchReturnFiles.Line("021000029999999", "R01", 1000),
            AchReturnFiles.Return(test.Second, "R61"));

        // Act
        var result = await test.ImportAsync(file);

        // Assert
        var total = result.Problems.Count + result.MoreProblems;
        var own = Assert.Single(test.Handler.Imports);
        Assert.Equal(AchReturnImportResult.MaxProblems, result.Problems.Count);
        Assert.True(total >= 252, $"{total} problems were counted.");
        Assert.Equal((result.Problems.Count, result.MoreProblems), (own.Problems.Count, own.MoreProblems));
        var logged = Assert.Single(test.Context.ReturnLog.At(Microsoft.Extensions.Logging.LogLevel.Warning));
        Assert.Contains($"has {total} problems", logged, StringComparison.Ordinal);
        Assert.Equal(AchReturnImportResult.MaxProblems, logged.Split("is shorter than an addenda record").Length - 1);
    }

    [Fact]
    public async Task ImportAsync_ManyProblemsOfOneFeature_DoNotHideThoseOfAnother()
    {
        // Arrange: 120 disputes of a payment of another feature come before one of this feature.
        var test = await AchReturnTest.CreateAsync();
        var other = new RecordingAchEntryHandler { OwnerKind = "OtherPayment" };
        test.Context.Handlers.Add(other);
        test.Second.OwnerKind = other.OwnerKind;
        var lines = Enumerable.Range(0, 120)
            .Select(number => new AchOriginatedEntry
            {
                ItemId = "extra-" + number,
                FileId = test.Second.FileId,
                OwnerKind = other.OwnerKind,
                OwnerId = "extra-" + number,
                TraceNumber = (21000028000000 + number).ToString("D15", System.Globalization.CultureInfo.InvariantCulture),
                RoutingNumber = test.Second.RoutingNumber,
                Amount = 5m,
            })
            .ToList();
        test.Context.Entries.Entries.AddRange(lines);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build([.. lines.Select(entry => AchReturnFiles.Return(entry, "R61")), AchReturnFiles.Return(test.First, "R61")]));

        // Assert
        var own = Assert.Single(test.Handler.Imports);
        var others = Assert.Single(other.Imports);
        Assert.Equal((100, 21), (result.Problems.Count, result.MoreProblems));
        Assert.Equal((1, 0), (own.Problems.Count, own.MoreProblems));
        Assert.Equal((100, 20), (others.Problems.Count, others.MoreProblems));
    }

    [Fact]
    public async Task ImportAsync_ATextWithoutReturns_SaysSo()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();

        // Act
        var result = await test.ImportAsync("Not a bank file");

        // Assert
        Assert.NotEmpty(result.Problems);
        Assert.Empty(test.Context.Items.Entries);
    }

    [Fact]
    public async Task Notice_WaitsWithItsDueDate_ThenCorrectsOnlyTheAccountItIsFor_Once()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var file = AchReturnFiles.Build(AchReturnFiles.Notice(test.First, "C01", "987654321"));

        // Act
        var imported = await test.ImportAsync(file);
        var importedAgain = await test.ImportAsync(file);
        var before = await test.NumberOfAsync(test.FirstAccount);
        var item = Assert.Single(test.Context.Items.Entries);
        var applied = await test.Context.ReturnService.ApplyNoticeAsync(item.ItemId, SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        var status = applied.Status;
        await test.Context.Banking.Service.ChangeStatusAsync(test.FirstAccount, BankAccountStatus.Verified, "Called the bank", cancellationToken: TestContext.Current.CancellationToken);
        await test.Context.ReturnService.ApplyNoticeAsync(item.ItemId, SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        await test.ImportAsync(file, applyNotices: true);

        // Assert: six banking days from Friday the 13th.
        Assert.Equal((1, 1), (imported.Pending, importedAgain.AlreadyImported));
        Assert.Equal(new DateOnly(2026, 11, 23), item.DueDate);
        Assert.Equal("123456789", before);
        Assert.Equal(AchReturnItemStatus.Applied, status);
        Assert.Equal("987654321", await test.NumberOfAsync(test.FirstAccount));
        Assert.Equal("5550001112222", await test.NumberOfAsync(test.SecondAccount));
        Assert.Equal(BankAccountStatus.Verified, test.FirstAccount.Status);
        Assert.Equal(BankAccountStatus.Verified, test.SecondAccount.Status);
    }

    [Theory]
    [InlineData("C01", "987654321", false)]
    [InlineData("C02", "011000015", false)]
    [InlineData("C05", "37", true)]
    public async Task Notice_AboutADebit_ImportedByHand_LetsNoMoneyGoToANewNumber_UntilTheAccountIsCheckedAgain(string code, string correctedData, bool canReceive)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync(debit: true);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Notice(test.First, code, correctedData)), applyNotices: true);

        // Assert: debits go on.
        var item = Assert.Single(result.Items);

        Assert.Equal((1, canReceive ? 0 : 1), (result.Corrected, result.AccountsToCheck));
        Assert.Equal((BankAccountStatus.Verified, canReceive), (test.FirstAccount.Status, test.FirstAccount.CanReceivePayments()));
        Assert.Equal((BankAccountStatus.Verified, !canReceive), (item.AccountStatus, item.NeedsAccountCheck));

        // Act and assert: somebody checks it.
        Assert.True(await test.Context.Banking.Service.ChangeStatusAsync(test.FirstAccount, BankAccountStatus.Unverified, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(await test.Context.Banking.Service.ChangeStatusAsync(test.FirstAccount, BankAccountStatus.Verified, "Called the bank", cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(test.FirstAccount.CanReceivePayments());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Notice_AboutADebit_TheSiteFetchedFromTheBank_LeavesTheAccountAsItWas(bool applyAtOnce)
    {
        // Arrange
        var transport = new StubAchFileTransport();
        var test = await AchReturnTest.CreateAsync(debit: true, transport: transport);

        transport.Waiting.Add(new AchIncomingFile
        {
            Key = "1",
            FileName = "corrections.txt",
            Content = System.Text.Encoding.ASCII.GetBytes(AchReturnFiles.Build(AchReturnFiles.Notice(test.First, "C01", "987654321"))),
        });

        // Act
        await test.Context.ReturnService.ReceiveAsync(applyAtOnce, TestContext.Current.CancellationToken);
        await test.Context.ReturnService.ApplyPendingNoticesAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("987654321", await test.NumberOfAsync(test.FirstAccount));
        Assert.True(test.FirstAccount.CanReceivePayments());
        Assert.False(Assert.Single(test.Context.Items.Entries).NeedsAccountCheck);
    }

    [Fact]
    public async Task Notice_ForAnAccountThatHasTheCorrectedNumbersAlready_SaysWhichStatusItHas()
    {
        // Arrange: somebody entered the number the bank asks for, and nobody checked it.
        var test = await AchReturnTest.CreateAsync(debit: true);
        test.Context.Banking.Now = test.Context.Banking.Now.AddDays(1);
        Assert.Empty(test.Context.Banking.Service.ApplyNumbers(test.FirstAccount, test.FirstAccount.RoutingNumber, "987654321"));
        await test.Context.Banking.Manager.UpdateAsync(test.FirstAccount, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Notice(test.First, "C01", "987654321")), applyNotices: true);

        // Assert
        var item = Assert.Single(result.Items);

        Assert.Equal((AchReturnItemStatus.Applied, BankAccountStatus.Unverified, true, 1), (item.Status, item.AccountStatus, item.NeedsAccountCheck, result.AccountsToCheck));
    }

    [Fact]
    public async Task Notice_ForAnAccountWhoseNumbersChangedSince_ChangesNothing()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var file = AchReturnFiles.Build(AchReturnFiles.Notice(test.First, "C01", "987654321"));
        test.Context.Banking.Now = test.Context.Banking.Now.AddDays(1);
        Assert.Empty(test.Context.Banking.Service.ApplyNumbers(test.FirstAccount, "011000015", "777000777"));
        await test.Context.Banking.Manager.UpdateAsync(test.FirstAccount, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var result = await test.ImportAsync(file, applyNotices: true);

        // Assert
        Assert.Equal((0, 1), (result.Corrected, result.NeedsReview));
        Assert.Equal("777000777", await test.NumberOfAsync(test.FirstAccount));
    }

    [Fact]
    public async Task Notice_ThatNamesAnotherBank_OrThatTheSiteDoesNotApply_WaitsForAPerson()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var otherBank = new AchReturnFiles.Line(test.First.TraceNumber, "C01", 0, "01100001", "987654321");
        var name = AchReturnFiles.Notice(test.Second, "C04", "LEE DOE");

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(otherBank, name), applyNotices: true);

        // Assert
        Assert.Equal((0, 2), (result.Corrected, result.NeedsReview));
        Assert.Equal("123456789", await test.NumberOfAsync(test.FirstAccount));
    }

    [Fact]
    public async Task Notice_NeverShowsTheCorrectedNumber_InTheRecordTheProblemsOrTheEvents()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Notice(test.First, "C01", "987654321")));

        // Assert
        Assert.DoesNotContain("987654321", JsonSerializer.Serialize(Assert.Single(result.Items)), StringComparison.Ordinal);
        Assert.DoesNotContain(result.Problems, problem => problem.Contains("987654321", StringComparison.Ordinal));
        Assert.DoesNotContain("987654321", JsonSerializer.Serialize(global::CrestApps.OrchardCore.Banking.AchOrigination.Workflows.AchOriginationWorkflowObserver.Input(test.Context.Observer.Items[0])), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyPendingNoticesAsync_AppliesThoseThatWait()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Notice(test.First, "C01", "987654321"), AchReturnFiles.Notice(test.Second, "C05", "37")));

        // Act
        var count = await test.Context.ReturnService.ApplyPendingNoticesAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, count);
        Assert.Equal((BankAccountKind.Savings, BankAccountStatus.Unverified), (test.SecondAccount.Kind, test.SecondAccount.Status));
        Assert.Equal("987654321", await test.NumberOfAsync(test.FirstAccount));
    }

    [Fact]
    public async Task Notice_ThatCorrectsTheKindOfAClosedAccount_WaitsForAPerson()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        await test.Context.Banking.Service.ChangeStatusAsync(test.SecondAccount, BankAccountStatus.Closed, "Closed", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Notice(test.Second, "C05", "37")), applyNotices: true);

        // Assert
        Assert.Equal((0, 1), (result.Corrected, result.NeedsReview));
        Assert.Equal((BankAccountKind.Checking, BankAccountStatus.Closed), (test.SecondAccount.Kind, test.SecondAccount.Status));
    }

    [Fact]
    public async Task ImportAsync_WaitsForWhatIsChangingTheFile()
    {
        // Arrange: a person is rejecting or sending the file the return is for.
        var test = await AchReturnTest.CreateAsync();
        var other = await test.Context.Locks.AcquireLockAsync("AchOrigination:File:" + test.First.FileId);

        // Act
        var import = test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")));
        var finishedFirst = await Task.WhenAny(import, Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken)) == import;
        var before = test.First.ReturnCode;
        await other.DisposeAsync();
        var result = await import;

        // Assert
        Assert.False(finishedFirst);
        Assert.Null(before);
        Assert.Equal((1, "R01"), (result.Returned, test.First.ReturnCode));
    }

    [Fact]
    public async Task ReviewAsync_ClosesTheItem_AndNothingElse()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R61")))).Items);

        // Act
        var hidden = await test.Context.ReturnService.ReviewAsync(item.ItemId, "Seen", new SourceAccessFilter([AchReturnTest.Source], []), TestContext.Current.CancellationToken);
        var reviewed = await test.Context.ReturnService.ReviewAsync(item.ItemId, "The bank kept the money", SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        var again = await test.Context.ReturnService.ReviewAsync(item.ItemId, "Again", SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(hidden);
        Assert.True(reviewed);
        Assert.False(again);
        Assert.Equal((AchReturnItemStatus.Reviewed, "The bank kept the money"), (item.Status, item.Note));
        Assert.Null(test.First.ReturnCode);
    }

    [Fact]
    public async Task ReceiveAsync_ReadsTheFilesOfTheTransportsInUse_AndATransportThatGivesOneTwiceChangesNothing()
    {
        // Arrange
        var transport = new StubAchFileTransport();
        var test = await AchReturnTest.CreateAsync(transport: transport);
        transport.Waiting.Add(new AchIncomingFile { Key = "in/1", FileName = "ret.txt", Content = Encoding.ASCII.GetBytes(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01"))) });

        // Act
        var first = await test.Context.ReturnService.ReceiveAsync(applyNotices: false, TestContext.Current.CancellationToken);
        var second = await test.Context.ReturnService.ReceiveAsync(applyNotices: false, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((1, 0, 1), (first.Returned, second.Returned, second.AlreadyImported));
        Assert.Equal((true, true), (first.Completed, second.Completed));
        Assert.Equal(["in/1", "in/1"], transport.Acknowledged);
        Assert.All(transport.Originators, originator => Assert.Equal((test.First.ProfileId, "1123456789"), (originator.Id, originator.ImmediateOrigin)));
    }

    [Fact]
    public async Task ReceiveAsync_WhileAnotherImportRuns_LeavesTheFileAtTheBank_AndTakesItNextTime()
    {
        // Arrange
        var transport = new StubAchFileTransport();
        var test = await AchReturnTest.CreateAsync(transport: transport);
        transport.Waiting.Add(new AchIncomingFile { Key = "in/1", FileName = "ret.txt", Content = Encoding.ASCII.GetBytes(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01"))) });
        var other = await test.Context.Locks.AcquireLockAsync("AchOrigination:Returns");

        // Act
        var blocked = await test.Context.ReturnService.ReceiveAsync(applyNotices: false, TestContext.Current.CancellationToken);
        var acknowledgedEarly = transport.Acknowledged.Count;
        await other.DisposeAsync();
        var received = await test.Context.ReturnService.ReceiveAsync(applyNotices: false, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((false, 0, 0), (blocked.Completed, blocked.Returned, acknowledgedEarly));
        Assert.Contains("Try again", Assert.Single(blocked.Problems), StringComparison.Ordinal);
        Assert.Equal((true, 1), (received.Completed, received.Returned));
        Assert.Equal(["in/1"], transport.Acknowledged);
    }

    [Fact]
    public async Task ReceiveAsync_ABankThatCannotBeReached_IsReportedAndLogged()
    {
        // Arrange
        var transport = new StubAchFileTransport();
        var test = await AchReturnTest.CreateAsync(transport: transport);
        transport.Failure = new TaskCanceledException("The request timed out.", new TimeoutException());

        // Act
        var result = await test.Context.ReturnService.ReceiveAsync(applyNotices: false, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Completed);
        Assert.Contains("could not be read", Assert.Single(result.Problems), StringComparison.Ordinal);
        Assert.Contains(test.First.ProfileId, Assert.Single(test.Context.ReturnLog.At(Microsoft.Extensions.Logging.LogLevel.Error)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReturnThatCameWhileTheFeatureOfItsPaymentWasOff_IsAppliedOnceItIsOn(bool importAgain)
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var file = AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01"));
        test.Context.Handlers.Clear();
        var item = Assert.Single((await test.ImportAsync(file)).Items);
        var (held, codeBefore) = ((item.Status, item.CanRetry), test.First.ReturnCode);
        var stillOff = await test.Context.ReturnService.RetryAsync(item.ItemId, SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        var heldStatus = stillOff.Status;
        test.Context.Handlers.Add(test.Handler);

        // Act
        if (importAgain)
        {
            await test.ImportAsync(file);
        }
        else
        {
            await test.Context.ReturnService.RetryAsync(item.ItemId, SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        }

        await test.Context.ReturnService.RetryAsync(item.ItemId, SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        var repeated = await test.ImportAsync(file);

        // Assert
        Assert.Equal(((AchReturnItemStatus.NeedsReview, true), null), (held, codeBefore));
        Assert.Equal(AchReturnItemStatus.NeedsReview, heldStatus);
        Assert.Equal([("p1", "R01")], test.Handler.Returned);
        Assert.Equal((AchReturnItemStatus.Applied, false, "R01"), (item.Status, item.CanRetry, test.First.ReturnCode));
        Assert.Equal(1, repeated.AlreadyImported);
        Assert.Single(test.Context.Items.Entries);
        Assert.Single(test.Context.Observer.Items, change => change.IsNew);
    }

    [Fact]
    public async Task RetryAsync_AReturnThatNeedsAPersonForAnotherReason_ChangesNothing()
    {
        // Arrange
        var test = await AchReturnTest.CreateAsync();
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(new AchReturnFiles.Line(test.First.TraceNumber, "R01", 9999)))).Items);

        // Act
        var retried = await test.Context.ReturnService.RetryAsync(item.ItemId, SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        var hidden = await test.Context.ReturnService.RetryAsync(item.ItemId, new SourceAccessFilter([AchReturnTest.Source], []), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((AchReturnItemStatus.NeedsReview, false), (retried.Status, retried.CanRetry));
        Assert.Null(hidden);
        Assert.Empty(test.Handler.Returned);
    }

    [Fact]
    public async Task ImportAsync_TellsEachFeatureOnlyOfItsOwnPayments_AndOfTheFile()
    {
        // Arrange: the second payment belongs to another feature.
        var test = await AchReturnTest.CreateAsync();
        var other = new RecordingAchEntryHandler { OwnerKind = "OtherPayment" };
        test.Context.Handlers.Add(other);
        test.Second.OwnerKind = other.OwnerKind;

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(
            AchReturnFiles.Return(test.First, "R01"),
            AchReturnFiles.Return(test.Second, "R61"),
            new AchReturnFiles.Line("021000029999999", "R01", 1000)));

        // Assert
        var own = Assert.Single(test.Handler.Imports);
        var others = Assert.Single(other.Imports);
        Assert.Equal(2, result.Problems.Count);
        Assert.Contains("021000029999999", Assert.Single(own.Problems), StringComparison.Ordinal);
        Assert.Equal(2, others.Problems.Count);
        Assert.Contains(others.Problems, problem => problem.Contains("R61", StringComparison.Ordinal));
        Assert.Equal((1, 0), (own.Returned, others.Returned));
        Assert.DoesNotContain(others.Items, item => item.OwnerKind == RecordingAchEntryHandler.Kind);
    }
}
