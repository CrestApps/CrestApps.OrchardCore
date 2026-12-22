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
        var test = await CreateAsync();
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
        var test = await CreateAsync();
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
        var test = await CreateAsync();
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
        var test = await CreateAsync();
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
        var test = await CreateAsync();
        test.Second.TraceNumber = test.First.TraceNumber;

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01")));

        // Assert
        Assert.Contains("More than one", Assert.Single(result.Items).Note, StringComparison.Ordinal);
        Assert.Empty(test.Handler.Returned);
    }

    [Theory]
    [InlineData("R61", AchReturnItemKind.DishonoredReturn)]
    [InlineData("R68", AchReturnItemKind.DishonoredReturn)]
    [InlineData("R71", AchReturnItemKind.ContestedReturn)]
    [InlineData("R74", AchReturnItemKind.ContestedReturn)]
    public async Task ImportAsync_ADishonoredOrContestedReturn_IsForAPersonAndClosesNoPayment(string code, AchReturnItemKind kind)
    {
        // Arrange
        var test = await CreateAsync();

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
        var test = await CreateAsync();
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
        var test = await CreateAsync();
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
        var test = await CreateAsync();
        await test.Context.FileService.RejectAsync(test.First.FileId, "Never sent", TestContext.Current.CancellationToken);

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
        var test = await CreateAsync(debit: true);

        // Act
        var result = await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R10")));

        // Assert
        Assert.Equal((1, true), (result.Returned, result.Items[0].IsDebit));
        Assert.Equal([("p1", "R10")], test.Handler.Returned);
        Assert.False(string.IsNullOrEmpty(result.Items[0].Action));
    }

    [Fact]
    public async Task ImportAsync_ATextWithoutReturns_SaysSo()
    {
        // Arrange
        var test = await CreateAsync();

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
        var test = await CreateAsync();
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

    [Fact]
    public async Task Notice_ForAnAccountWhoseNumbersChangedSince_ChangesNothing()
    {
        // Arrange
        var test = await CreateAsync();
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
        var test = await CreateAsync();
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
        var test = await CreateAsync();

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
        var test = await CreateAsync();
        await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Notice(test.First, "C01", "987654321"), AchReturnFiles.Notice(test.Second, "C05", "37")));

        // Act
        var count = await test.Context.ReturnService.ApplyPendingNoticesAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, count);
        Assert.Equal(BankAccountKind.Savings, test.SecondAccount.Kind);
        Assert.Equal("987654321", await test.NumberOfAsync(test.FirstAccount));
    }

    [Fact]
    public async Task ReviewAsync_ClosesTheItem_AndNothingElse()
    {
        // Arrange
        var test = await CreateAsync();
        var item = Assert.Single((await test.ImportAsync(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R61")))).Items);

        // Act
        var hidden = await test.Context.ReturnService.ReviewAsync(item.ItemId, "Seen", new SourceAccessFilter([RecordingSource], []), TestContext.Current.CancellationToken);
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
        var test = await CreateAsync(transport: transport);
        transport.Waiting.Add(new AchIncomingFile { FileName = "ret.txt", Content = Encoding.ASCII.GetBytes(AchReturnFiles.Build(AchReturnFiles.Return(test.First, "R01"))) });

        // Act
        var first = await test.Context.ReturnService.ReceiveAsync(applyNotices: false, TestContext.Current.CancellationToken);
        var second = await test.Context.ReturnService.ReceiveAsync(applyNotices: false, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((1, 0, 1), (first.Returned, second.Returned, second.AlreadyImported));
    }

    private const string RecordingSource = "Payroll";

    private static async Task<ReturnTest> CreateAsync(bool debit = false, StubAchFileTransport transport = null)
    {
        var context = new AchOriginationTestContext();
        var handler = new RecordingAchEntryHandler();

        context.Handlers.Add(handler);

        if (transport is not null)
        {
            context.Transports.Add(transport);
        }

        var profile = await context.OriginatorAsync(change: profile => profile.TransportName = transport?.Name);
        var first = await context.AccountAsync("123456789", "pat");
        var second = await context.AccountAsync("5550001112222", "lee");
        var request = AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(first, "p1", 10m, debit), AchOriginationTestContext.Entry(second, "p2", 20m, debit));

        request.SourceKind = RecordingSource;

        var result = await context.FileService.CreateAsync(request, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return new ReturnTest(context, handler, first, second, context.Entries.Entries[0], context.Entries.Entries[1]);
    }

    private sealed record ReturnTest(
        AchOriginationTestContext Context,
        RecordingAchEntryHandler Handler,
        BankAccount FirstAccount,
        BankAccount SecondAccount,
        AchOriginatedEntry First,
        AchOriginatedEntry Second)
    {
        public Task<AchReturnImportResult> ImportAsync(string content, bool applyNotices = false, SourceAccessFilter access = null)
            => Context.ReturnService.ImportAsync(new AchReturnImportRequest { Content = content, FileName = "returns.txt", ApplyNotices = applyNotices, Access = access }, TestContext.Current.CancellationToken);

        public async Task<string> NumberOfAsync(BankAccount account)
            => await Context.Banking.Service.RevealAccountNumberAsync(account, "test", TestContext.Current.CancellationToken);
    }
}
