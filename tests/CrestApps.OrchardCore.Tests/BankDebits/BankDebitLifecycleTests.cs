using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// A debit from the request to the end: made once, sent once, paid only after the clearing time, and ended by the bank's
/// return in the way its code asks for.
/// </summary>
public sealed class BankDebitLifecycleTests
{
    private readonly BankDebitsTestContext _context = new();

    [Fact]
    public async Task ADebit_CountsAsPaid_OnlyAfterItsClearingTime()
    {
        // Arrange
        var (_, debit, fileId) = await FiledAsync();

        Assert.Equal(BankDebitStatus.Batched, debit.Status);

        // Act and assert: sent on Friday for Monday, and paid five banking days after it.
        await _context.SendAsync(fileId);
        Assert.Equal(BankDebitStatus.Transmitted, debit.Status);
        Assert.Equal(new DateOnly(2026, 11, 23), debit.Current.ClearsOn);

        await AdvanceOnAsync(16);
        Assert.Equal(BankDebitStatus.Settling, debit.Status);

        await AdvanceOnAsync(22);
        Assert.Equal(BankDebitStatus.Settling, debit.Status);

        await AdvanceOnAsync(23);
        Assert.Equal(BankDebitStatus.Cleared, debit.Status);
        Assert.NotNull(debit.ClearedUtc);
    }

    [Fact]
    public async Task ADebitInAFileThatWasNotSent_NeverCountsAsPaid()
    {
        var (_, debit, _) = await FiledAsync();

        await AdvanceOnAsync(30);

        Assert.Equal(BankDebitStatus.Batched, debit.Status);
    }

    [Fact]
    public async Task CreateAsync_AgainWithTheSameKey_GivesTheSameDebit()
    {
        // Arrange
        var account = await AccountAsync();
        var request = BankDebitsTestContext.Request(account);

        // Act
        var first = await _context.Service.CreateAsync(request, TestContext.Current.CancellationToken);
        var second = await _context.Service.CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(second.AlreadyExisted);
        Assert.Equal(first.Debit.ItemId, second.Debit.ItemId);
        Assert.Single(_context.Store.Entries);
        Assert.Single(_context.Authorizations.Uses);
    }

    [Fact]
    public async Task CreateAsync_AtTheSameTime_MakesOneDebit()
    {
        // Arrange
        var account = await AccountAsync();
        var request = BankDebitsTestContext.Request(account);

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => _context.Service.CreateAsync(request, TestContext.Current.CancellationToken))));

        // Assert
        Assert.Single(_context.Store.Entries);
        Assert.Single(results.Where(result => result.Debit is not null).Select(result => result.Debit.ItemId).Distinct());
    }

    [Fact]
    public async Task CreateAsync_WithAnotherKey_WhileADebitOfTheBalanceIsOpen_IsRefused()
    {
        // Arrange
        var account = await AccountAsync();
        var again = BankDebitsTestContext.Request(account);

        again.IdempotencyKey = "another-try";
        await _context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken);

        // Act
        var result = await _context.Service.CreateAsync(again, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Single(_context.Store.Entries);
    }

    [Theory]
    [InlineData(BankAccountStatus.Unverified)]
    [InlineData(BankAccountStatus.Failed)]
    [InlineData(BankAccountStatus.Closed)]
    public async Task CreateAsync_FromAnAccountThatIsNotVerified_IsRefused(BankAccountStatus status)
    {
        // Arrange
        var account = await AccountAsync();

        account.Status = status;

        // Act
        var result = await _context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankDebitFailure.AccountUnusable, result.Failure);
        Assert.Empty(_context.Store.Entries);
    }

    [Fact]
    public async Task CreateAsync_FromAnAccountOfSomeoneElse_IsRefused()
    {
        // Arrange
        await AccountAsync();

        var other = await _context.Ach.AccountAsync("987656789", "sam");

        // Act
        var result = await _context.Service.CreateAsync(BankDebitsTestContext.Request(other), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(_context.Store.Entries);
    }

    [Fact]
    public async Task CreateAsync_AboveWhatTheAuthorizationAllows_IsRefused()
    {
        var account = await AccountAsync();

        var result = await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, amount: 5_000.01m), TestContext.Current.CancellationToken);

        Assert.Equal(BankDebitFailure.AuthorizationRevoked, result.Failure);
        Assert.Empty(_context.Store.Entries);
    }

    [Theory]
    [InlineData("R02", BankDebitFailure.AccountUnusable, false)]
    [InlineData("R03", BankDebitFailure.AccountUnusable, false)]
    [InlineData("R04", BankDebitFailure.AccountUnusable, false)]
    [InlineData("R05", BankDebitFailure.AuthorizationRevoked, true)]
    [InlineData("R07", BankDebitFailure.AuthorizationRevoked, true)]
    [InlineData("R10", BankDebitFailure.AuthorizationRevoked, true)]
    [InlineData("R11", BankDebitFailure.AuthorizationRevoked, true)]
    [InlineData("R29", BankDebitFailure.AuthorizationRevoked, true)]
    public async Task AReturnThatEndsTheDebit_StopsTheNextOneAtOnce(string code, BankDebitFailure failure, bool needsReview)
    {
        // Arrange
        var (account, debit, fileId) = await FiledAsync();

        await _context.SendAsync(fileId);
        await AdvanceOnAsync(17);

        // Act: nothing else ran since, so the account is still verified and the authorization still active.
        await _context.ReturnAsync(debit, code);

        var next = await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankDebitStatus.Returned, debit.Status);
        Assert.Equal(failure, debit.Failure);
        Assert.Equal(code, debit.ReturnCode);

        if (needsReview)
        {
            Assert.True(debit.NeedsReview);
        }

        Assert.False(next.Succeeded);
        Assert.Equal(failure, next.Failure);
        Assert.Single(_context.Store.Entries);
    }

    [Theory]
    [InlineData("R01")]
    [InlineData("R09")]
    public async Task AReturnForMissingFunds_IsPresentedAgain_AtMostTwice(string code)
    {
        // Arrange
        var (_, debit, fileId) = await FiledAsync();
        var files = 1;

        // Act
        while (true)
        {
            await _context.SendAsync(fileId);
            _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddDays(4);
            await _context.ReturnAsync(debit, code);

            if (debit.Status != BankDebitStatus.Created)
            {
                break;
            }

            Assert.NotNull(debit.NotBefore);
            _context.Ach.Banking.Now = debit.NotBefore.Value.ToDateTime(new TimeOnly(15, 0), DateTimeKind.Utc);
            fileId = await _context.FileAsync(_context.Ach.Profiles.Entries.Single());
            files++;
        }

        // Assert: three presentments in all, each with its own trace number, and still one charge on the authorization.
        Assert.Equal(3, files);
        Assert.Equal(3, debit.Presentments.Select(presentment => presentment.TraceNumber).Distinct().Count());
        Assert.Equal(BankDebitStatus.Returned, debit.Status);
        Assert.Equal(BankDebitFailure.InsufficientFunds, debit.Failure);
        Assert.Single(_context.Authorizations.Uses);
    }

    [Theory]
    [InlineData("R01", BankDebitFailure.InsufficientFunds)]
    [InlineData("R10", BankDebitFailure.AuthorizationRevoked)]
    public async Task AReturnAfterClearing_EndsTheDebitForAPerson_AndIsNeverPresentedAgain(string code, BankDebitFailure failure)
    {
        // Arrange
        var (_, debit, fileId) = await FiledAsync();

        await _context.SendAsync(fileId);
        await AdvanceOnAsync(16);
        await AdvanceOnAsync(23);
        Assert.Equal(BankDebitStatus.Cleared, debit.Status);

        // Act
        await _context.ReturnAsync(debit, code);

        // Assert
        Assert.Equal(BankDebitStatus.Returned, debit.Status);
        Assert.Equal(failure, debit.Failure);
        Assert.True(debit.NeedsReview);
        Assert.Single(debit.Presentments);
    }

    [Fact]
    public async Task AFileThatWasNotSent_GivesItsDebitsBack()
    {
        // Arrange
        var (_, debit, fileId) = await FiledAsync();

        // Act
        await _context.Ach.FileService.RejectAsync(fileId, "The bank was closed", cancellationToken: TestContext.Current.CancellationToken);

        var next = await _context.FileAsync(_context.Ach.Profiles.Entries.Single());

        // Assert
        Assert.NotEqual(fileId, next);
        Assert.Equal(BankDebitStatus.Batched, debit.Status);
        Assert.Equal(next, debit.Current.FileId);
        Assert.Single(debit.Presentments);
    }

    [Fact]
    public async Task CancelAsync_EndsADebitInNoFile_AndLeavesOneInAFile()
    {
        // Arrange
        var (account, filed, _) = await FiledAsync();
        var waiting = (await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2"), TestContext.Current.CancellationToken)).Debit;

        // Act
        var canceled = await _context.Service.CancelAsync(waiting.ItemId, "Paid by check", TestContext.Current.CancellationToken);
        var left = await _context.Service.CancelAsync(filed.ItemId, "Paid by check", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(canceled);
        Assert.Equal(BankDebitStatus.Canceled, waiting.Status);
        Assert.False(left);
        Assert.Equal(BankDebitStatus.Batched, filed.Status);
    }

    [Fact]
    public async Task CreateFileAsync_AboveTheOriginatorsLimit_TakesTheOldestThatFit()
    {
        // Arrange
        var originator = await _context.Ach.OriginatorAsync(change: profile => profile.MaxFileDebits = 100m);
        var account = await AccountAsync();

        foreach (var (id, amount) in new[] { ("1", 70m), ("2", 50m), ("3", 30m), ("4", 100.01m) })
        {
            Assert.True((await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, id, amount), TestContext.Current.CancellationToken)).Succeeded);
            _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddMinutes(1);
        }

        // Act
        var result = await _context.Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = originator.ItemId }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(100m, result.Total);
        Assert.Equal(["1", "3"], _context.Store.Entries.Where(debit => debit.Status == BankDebitStatus.Batched).Select(debit => debit.Source.Id));
        Assert.Equal(2, result.Waiting);
        Assert.Single(result.Problems);
    }

    private async Task<BankAccount> AccountAsync()
    {
        var account = await _context.Ach.AccountAsync("123456789");

        _context.Authorize("6789");

        return account;
    }

    private async Task<(BankAccount Account, BankDebit Debit, string FileId)> FiledAsync()
    {
        var originator = await _context.Ach.OriginatorAsync();
        var account = await AccountAsync();
        var result = await _context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(' ', result.Errors));

        var fileId = await _context.FileAsync(originator);

        Assert.True(Assert.Single(_context.Ach.Entries.Entries).IsDebit);
        Assert.Equal(AchFileStatus.Created, _context.Ach.Files.Entries.Single(file => file.ItemId == fileId).Status);

        return (account, result.Debit, fileId);
    }

    private async Task AdvanceOnAsync(int dayInNovember)
    {
        _context.Ach.Banking.Now = new DateTime(2026, 11, dayInNovember, 15, 0, 0, DateTimeKind.Utc);
        await _context.Service.AdvanceAsync(TestContext.Current.CancellationToken);
    }
}
