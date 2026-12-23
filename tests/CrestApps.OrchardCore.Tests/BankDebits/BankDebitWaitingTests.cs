using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// What ends a debit and what only makes it wait, and what happens to its file while Bank Debits is off.
/// </summary>
public sealed class BankDebitWaitingTests
{
    private readonly BankDebitsTestContext _context = new();

    [Fact]
    public async Task CreateFileAsync_WhenThePeriodsChargesAreUsedUp_KeepsTheDebitWaiting()
    {
        // Arrange
        var (_, debit) = await CreateAsync();
        var originator = await _context.Ach.OriginatorAsync();

        _context.Authorizations.IsLimitReached = true;

        // Act
        var result = await CreateFileAsync(originator);

        // Assert
        Assert.Equal((BankDebitStatus.Created, BankDebitFailure.None), (debit.Status, debit.Failure));
        Assert.Equal(1, result.Waiting);
        Assert.Contains("limit", Assert.Single(result.Problems), StringComparison.Ordinal);
        Assert.Contains("limit", debit.WaitingReason, StringComparison.Ordinal);

        // Act and assert: it goes on in the next period.
        _context.Authorizations.IsLimitReached = false;
        await _context.FileAsync(originator);
        Assert.Equal((BankDebitStatus.Batched, (string)null), (debit.Status, debit.WaitingReason));
    }

    [Fact]
    public async Task CreateFileAsync_WithADebitAboveTheOriginatorsLimit_SaysWhyItWaits_AndADebitThatEndsWaitsForNothing()
    {
        // Arrange
        var (_, debit) = await CreateAsync();
        var originator = await _context.Ach.OriginatorAsync(change: profile => profile.MaxFileDebits = 100m);

        // Act
        await CreateFileAsync(originator);
        var reason = debit.WaitingReason;
        await _context.Service.CancelAsync(debit.ItemId, "Not needed", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("one file", reason, StringComparison.Ordinal);
        Assert.Equal((BankDebitStatus.Canceled, (string)null), (debit.Status, debit.WaitingReason));
    }

    [Fact]
    public async Task CreateFileAsync_OfADebitPresentedAgain_IsNoNewChargeOfThePeriod()
    {
        // Arrange
        var (_, debit) = await CreateAsync();

        await _context.SendAsync(await _context.FileAsync(await _context.Ach.OriginatorAsync()));
        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddDays(4);
        await _context.ReturnAsync(debit, "R01");
        _context.Ach.Banking.Now = debit.NotBefore.Value.ToDateTime(new TimeOnly(15, 0), DateTimeKind.Utc);
        _context.Authorizations.IsLimitReached = true;

        // Act
        await _context.FileAsync(_context.Ach.Profiles.Entries.Single());

        // Assert
        Assert.Equal((BankDebitStatus.Batched, 2), (debit.Status, debit.Presentments.Count));
    }

    [Theory]
    [InlineData("2027-11-16")]
    [InlineData("2126-11-15")]
    public async Task CreateFileAsync_WithADayFarAway_EndsNothing(string day)
    {
        // Arrange
        var (_, debit) = await CreateAsync();
        var originator = await _context.Ach.OriginatorAsync();

        _context.Authorizations.Authorizations.Single().Scope.EndDate = new DateOnly(2027, 1, 31);

        // Act
        var result = await CreateFileAsync(originator, DateOnly.ParseExact(day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

        // Assert
        Assert.Null(result.FileId);
        Assert.Single(result.Problems);
        Assert.Equal(BankDebitStatus.Created, debit.Status);
    }

    [Fact]
    public async Task CreateFileAsync_ForADayTheAuthorizationDoesNotCover_KeepsTheDebitWaiting()
    {
        // Arrange
        var (_, debit) = await CreateAsync();
        var originator = await _context.Ach.OriginatorAsync();

        _context.Authorizations.Authorizations.Single().Scope.EndDate = new DateOnly(2026, 11, 17);

        // Act
        var late = await CreateFileAsync(originator, new DateOnly(2026, 11, 20));
        var inTime = await CreateFileAsync(originator, new DateOnly(2026, 11, 17));

        // Assert
        Assert.Equal((null, 1), (late.FileId, late.Waiting));
        Assert.NotNull(inTime.FileId);
        Assert.Equal(BankDebitStatus.Batched, debit.Status);
    }

    [Fact]
    public async Task AFileSentWhileBankDebitsWasOff_StillClearsItsDebits()
    {
        // Arrange: somebody downloaded the file, and marks it sent when the feature is off.
        var (_, debit) = await CreateAsync();
        var fileId = await _context.FileAsync(await _context.Ach.OriginatorAsync());

        Assert.NotNull(await _context.Ach.FileService.DownloadAsync(fileId, TestContext.Current.CancellationToken));
        TurnOff();
        await _context.SendAsync(fileId);
        Assert.Equal(BankDebitStatus.Batched, debit.Status);

        // Act: the feature is on again a few days later.
        TurnOn();
        await AdvanceOnAsync(18);

        // Assert: it clears on the day it would have.
        Assert.Equal(new DateOnly(2026, 11, 23), debit.Current.ClearsOn);
        Assert.NotNull(debit.Current.TransmittedUtc);
        await AdvanceOnAsync(22);
        Assert.Equal(BankDebitStatus.Settling, debit.Status);
        await AdvanceOnAsync(23);
        Assert.Equal(BankDebitStatus.Cleared, debit.Status);
    }

    [Fact]
    public async Task AFileOfDebits_WhileBankDebitsIsOff_CannotBeDownloadedOrSent()
    {
        // Arrange
        var (_, debit) = await CreateAsync();
        var fileId = await _context.FileAsync(await _context.Ach.OriginatorAsync());

        TurnOff();

        // Act
        var content = await _context.Ach.FileService.DownloadAsync(fileId, TestContext.Current.CancellationToken);
        var sent = await _context.Ach.FileService.TransmitAsync(fileId, TestContext.Current.CancellationToken);
        var claimed = await _context.Ach.FileService.ClaimAsync(fileId, "pat", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(content);
        Assert.False(sent.Succeeded);
        Assert.False(claimed.Succeeded);
        Assert.Contains("Bank Debits", sent.Message, StringComparison.Ordinal);
        Assert.Equal(BankDebitStatus.Batched, debit.Status);
    }

    private void TurnOff()
    {
        _context.Ach.Handlers.Remove(_context.EntryHandler);
        _context.Ach.Observers.Remove(_context.FileObserver);
    }

    private void TurnOn()
    {
        _context.Ach.Handlers.Add(_context.EntryHandler);
        _context.Ach.Observers.Add(_context.FileObserver);
    }

    private async Task<(BankAccount Account, BankDebit Debit)> CreateAsync()
    {
        var account = await _context.Ach.AccountAsync("123456789");

        _context.Authorize("6789");

        return (account, (await _context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken)).Debit);
    }

    private Task<BankDebitFileResult> CreateFileAsync(AchOriginatorProfile originator, DateOnly? day = null)
        => _context.Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = originator.ItemId, EffectiveDate = day }, TestContext.Current.CancellationToken);

    private Task<BankDebitAdvanceResult> AdvanceOnAsync(int day)
    {
        _context.Ach.Banking.Now = new DateTime(2026, 11, day, 15, 0, 0, DateTimeKind.Utc);

        return _context.Service.AdvanceAsync(TestContext.Current.CancellationToken);
    }
}
