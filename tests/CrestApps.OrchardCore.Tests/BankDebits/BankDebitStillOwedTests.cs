using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// Days pass between a debit and its bank file. A balance that was settled another way meanwhile is not collected again.
/// </summary>
public sealed class BankDebitStillOwedTests
{
    private readonly BankDebitsTestContext _context = new();

    [Theory]
    [InlineData(0)]
    [InlineData(12549)]
    public async Task CreateFileAsync_WhenLessIsOwed_EndsTheDebit_AndTellsStaff(int cents)
    {
        // Arrange
        var debit = await CreateAsync(await AccountAsync(), "1");
        var originator = await _context.Ach.OriginatorAsync();

        _context.Balances.Owed["1"] = cents / 100m;

        // Act
        var result = await CreateFileAsync(originator);

        // Assert: also a part that is still owed is not collected by itself.
        Assert.Null(result.FileId);
        Assert.Equal((BankDebitStatus.Canceled, BankDebitFailure.NoLongerOwed, true), (debit.Status, debit.Failure, debit.NeedsReview));
        Assert.Contains("Pat Doe", Assert.Single(result.Problems), StringComparison.Ordinal);
        Assert.Empty(_context.Ach.Entries.Entries);
    }

    [Fact]
    public async Task CreateFileAsync_WhenTheBalanceHasAFractionOfACent_CollectsTheDebit()
    {
        // Arrange: whoever asked for the debit rounded the same balance.
        var debit = await CreateAsync(await AccountAsync(), "1");

        _context.Balances.Owed["1"] = debit.Amount - 0.004m;

        // Act
        var result = await CreateFileAsync(await _context.Ach.OriginatorAsync());

        // Assert
        Assert.Equal((1, BankDebitStatus.Batched), (result.Count, debit.Status));
    }

    [Fact]
    public async Task CreateFileAsync_WhenAReturnedDebitWasPaidMeanwhile_IsNotPresentedAgain()
    {
        // Arrange
        var debit = await ReturnedForFundsAsync();

        _context.Balances.Owed["1"] = 0m;

        // Act
        var result = await CreateFileAsync(_context.Ach.Profiles.Entries.Single());

        // Assert: it ends with the bank's answer.
        Assert.Null(result.FileId);
        Assert.Equal((BankDebitStatus.Returned, "R01", BankDebitFailure.NoLongerOwed), (debit.Status, debit.ReturnCode, debit.Failure));
        Assert.True(debit.NeedsReview);
    }

    [Fact]
    public async Task AFileWithADebitThatWasPaidMeanwhile_IsNotSent_AndTheOthersWaitForANewOne()
    {
        // Arrange
        var account = await AccountAsync();
        var paid = await CreateAsync(account, "1");
        var other = await CreateAsync(account, "2");
        var fileId = await _context.FileAsync(await _context.Ach.OriginatorAsync());

        _context.Balances.Owed["1"] = 0m;

        // Act 1
        var sent = await _context.Ach.FileService.TransmitAsync(fileId, TestContext.Current.CancellationToken);

        // Assert 1
        Assert.False(sent.Succeeded);
        Assert.Contains("Mark the file not sent and make a new one", sent.Message, StringComparison.Ordinal);

        // Act 2: the background task does what the message asks for.
        await _context.Service.AdvanceAsync(TestContext.Current.CancellationToken);

        // Assert 2
        Assert.Equal((BankDebitStatus.Canceled, BankDebitFailure.NoLongerOwed), (paid.Status, paid.Failure));
        Assert.Equal(BankDebitStatus.Created, other.Status);
        Assert.Equal(AchFileStatus.Rejected, (await _context.Ach.FileService.FindByIdAsync(fileId, TestContext.Current.CancellationToken)).Status);
        await _context.FileAsync(_context.Ach.Profiles.Entries.Single());
        Assert.Equal(BankDebitStatus.Batched, other.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenNobodyCanTellWhatIsOwed_TheDebitWaits_AndItsFileIsNotSent(bool isFeatureOff)
    {
        // Arrange
        var debit = await CreateAsync(await AccountAsync(), "1");
        var originator = await _context.Ach.OriginatorAsync();

        SetUnknown(isFeatureOff);

        // Act 1
        var waiting = await CreateFileAsync(originator);

        // Assert 1
        Assert.Null(waiting.FileId);
        Assert.Equal((BankDebitStatus.Created, false), (debit.Status, debit.NeedsReview));
        Assert.Single(waiting.Problems);

        // Act 2: known again for the file, and not when it is sent.
        _context.Balances.Owed.Clear();
        _context.Sources.Clear();
        _context.Sources.Add(_context.Balances);

        var fileId = await _context.FileAsync(originator);

        SetUnknown(isFeatureOff);

        var sent = await _context.Ach.FileService.TransmitAsync(fileId, TestContext.Current.CancellationToken);

        await _context.Service.AdvanceAsync(TestContext.Current.CancellationToken);

        // Assert 2: the file is kept, because the debit may be fine.
        Assert.False(sent.Succeeded);
        Assert.Equal(BankDebitStatus.Batched, debit.Status);
    }

    [Fact]
    public async Task CancelAsync_OfADebitThatWaitsToBePresentedAgain_EndsItWithTheBanksCode()
    {
        // Arrange
        var debit = await ReturnedForFundsAsync();

        // Act
        var canceled = await _context.Service.CancelAsync(debit.ItemId, "Paid by check", TestContext.Current.CancellationToken);
        var result = await CreateFileAsync(_context.Ach.Profiles.Entries.Single());

        // Assert
        Assert.True(canceled);
        Assert.Equal((BankDebitStatus.Returned, "R01", BankDebitFailure.InsufficientFunds), (debit.Status, debit.ReturnCode, debit.Failure));
        Assert.Equal("Paid by check", debit.FailureReason);
        Assert.Null(result.FileId);
    }

    private void SetUnknown(bool isFeatureOff)
    {
        if (isFeatureOff)
        {
            _context.Sources.Clear();
        }
        else
        {
            _context.Balances.Owed["1"] = null;
        }
    }

    private async Task<BankDebit> ReturnedForFundsAsync()
    {
        var debit = await CreateAsync(await AccountAsync(), "1");

        await _context.SendAsync(await _context.FileAsync(await _context.Ach.OriginatorAsync()));
        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddDays(4);
        await _context.ReturnAsync(debit, "R01");
        Assert.Equal(BankDebitStatus.Created, debit.Status);
        _context.Ach.Banking.Now = debit.NotBefore.Value.ToDateTime(new TimeOnly(15, 0), DateTimeKind.Utc);

        return debit;
    }

    private async Task<BankAccount> AccountAsync()
    {
        _context.Authorize("6789");

        return await _context.Ach.AccountAsync("123456789");
    }

    private async Task<BankDebit> CreateAsync(BankAccount account, string sourceId)
        => (await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, sourceId), TestContext.Current.CancellationToken)).Debit;

    private Task<BankDebitFileResult> CreateFileAsync(AchOriginatorProfile originator)
        => _context.Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = originator.ItemId }, TestContext.Current.CancellationToken);
}
