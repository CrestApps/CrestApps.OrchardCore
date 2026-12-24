using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// The payer's bank corrects an account with a notice of change after it processed a debit. It answers for the correction,
/// so what was sent goes on, unlike when a person enters other numbers.
/// </summary>
public sealed class BankDebitCorrectionTests
{
    private readonly BankDebitsTestContext _context = new();

    [Theory]
    [InlineData("C01", "987654321", BankAccountKind.Checking, "4321")]
    [InlineData("C02", "011000015", BankAccountKind.Checking, "6789")]
    [InlineData("C05", "37", BankAccountKind.Savings, "6789")]
    public async Task ACorrectionByTheBank_LeavesTheSentDebitAlone_AndTheAccountVerified(string code, string correctedData, BankAccountKind kind, string lastDigits)
    {
        // Arrange
        var (account, debit) = await SentAsync();

        // Act
        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);
        await _context.CorrectAsync(debit, code, correctedData);
        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((BankAccountStatus.Verified, kind, lastDigits), (account.Status, account.Kind, BankAccountNumbers.LastDigits(account)));
        Assert.False(debit.NeedsReview, debit.ReviewNote);
        await AdvanceOnAsync(16);
        await AdvanceOnAsync(23);
        Assert.Equal(BankDebitStatus.Cleared, debit.Status);
    }

    [Theory]
    [InlineData("Bank account ending in 6789", "987654321", "Bank account ending in 4321")]
    [InlineData("Bank account ending in 6789", null, "Bank account ending in 6789")]
    [InlineData("Reference 106789", "987654321", "Reference 106789")]
    [InlineData("6789", "987654321", "4321")]
    [InlineData("Operating account", "987654321", "Operating account")]
    [InlineData(null, "987654321", null)]
    public async Task ACorrection_KeepsANameThatEndsWithTheLastDigitsRight(string name, string number, string expected)
    {
        // Arrange
        var account = await _context.Ach.AccountAsync("123456789");

        account.Name = name;

        // Act
        Assert.Empty(_context.Ach.Banking.Service.ApplyCorrection(account, null, number, BankAccountKind.Savings));

        // Assert
        Assert.Equal(expected, account.Name);
    }

    // An account that also gets direct deposit is checked again after a correction.
    [Fact]
    public async Task ACorrectionThatNeedsANewCheck_LeavesTheSentDebitAlone()
    {
        // Arrange
        var (account, debit) = await SentAsync();

        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);
        Assert.Empty(_context.Ach.Banking.Service.ApplyCorrection(account, null, "987654321", null));
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Unverified, "The bank corrected the account.", cancellationToken: TestContext.Current.CancellationToken));

        // Act
        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);
        var next = await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(debit.NeedsReview, debit.ReviewNote);
        Assert.False(next.Succeeded);
    }

    // The bank corrected it about a payout. With only its kind corrected the authorization stays; with its number, only
    // when the site keeps it.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ACorrectionThatNeedsANewCheck_LeavesWaitingDebitsWaiting_AndSaysWhy(bool changesTheNumber, bool keeps)
    {
        // Arrange
        var (account, debit) = await WaitingAsync();
        var originator = await _context.Ach.OriginatorAsync();

        _context.Settings.KeepAuthorizationAfterCorrection = keeps;
        await CorrectForAPayoutAsync(account, changesTheNumber);

        // Act
        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);
        var refused = await _context.Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = originator.ItemId }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((null, 1, 0), (refused.FileId, refused.Waiting, refused.Ended));
        Assert.Equal((BankDebitStatus.Created, BankDebitFailure.None), (debit.Status, debit.Failure));
        Assert.Contains("checked again", debit.WaitingReason, StringComparison.Ordinal);

        // Act and assert: it goes on when the account is checked.
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Verified, "Called the bank", cancellationToken: TestContext.Current.CancellationToken));
        await _context.FileAsync(originator);
        Assert.Equal((BankDebitStatus.Batched, (string)null), (debit.Status, debit.WaitingReason));
    }

    // No number changed: staff only want the account checked again.
    [Theory]
    [InlineData(BankAccountStatus.Unverified)]
    [InlineData(BankAccountStatus.VerificationSent)]
    public async Task ACheckOfAnAccountThatDidNotChange_LeavesWaitingDebitsWaiting(BankAccountStatus status)
    {
        // Arrange
        var (account, debit) = await WaitingAsync();
        var originator = await _context.Ach.OriginatorAsync();

        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Unverified, "Check it again", cancellationToken: TestContext.Current.CancellationToken));

        if (status != BankAccountStatus.Unverified)
        {
            Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, status, "Deposits sent", cancellationToken: TestContext.Current.CancellationToken));
        }

        // Act
        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);
        var refused = await _context.Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = originator.ItemId }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((null, 1, 0), (refused.FileId, refused.Waiting, refused.Ended));
        Assert.Equal(BankDebitStatus.Created, debit.Status);
        Assert.Contains("checked again", debit.WaitingReason, StringComparison.Ordinal);

        // Act and assert
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Verified, "Called the bank", cancellationToken: TestContext.Current.CancellationToken));
        await _context.FileAsync(originator);
        Assert.Equal(BankDebitStatus.Batched, debit.Status);
    }

    [Fact]
    public async Task ACheckOfAnAccountThatDidNotChange_LeavesTheSentDebitAlone()
    {
        // Arrange
        var (account, debit) = await SentAsync();

        // Act
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Unverified, "Check it again", cancellationToken: TestContext.Current.CancellationToken));
        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(debit.NeedsReview, debit.ReviewNote);
    }

    [Fact]
    public async Task ACorrectionThatNeedsANewCheck_GivesUpTheFileThatWasNotSent_AndItsDebitWaits()
    {
        // Arrange
        var (account, debit) = await WaitingAsync();
        var originator = await _context.Ach.OriginatorAsync();
        var fileId = await _context.FileAsync(originator);

        await CorrectForAPayoutAsync(account, changesTheNumber: false);

        // Act
        var refused = await _context.Ach.FileService.TransmitAsync(fileId, TestContext.Current.CancellationToken);

        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Equal((BankDebitStatus.Created, false), (debit.Status, debit.NeedsReview));
        Assert.Contains("checked again", debit.WaitingReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANumberAPersonChanged_EndsTheWaitingDebit()
    {
        // Arrange
        var (account, debit) = await WaitingAsync();

        // Act
        await ChangeNumberAsync(account, "987654321");
        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((BankDebitStatus.Canceled, BankDebitFailure.AccountUnusable), (debit.Status, debit.Failure));
    }

    [Fact]
    public async Task ANumberAPersonChanged_AsksStaffToStopTheSentDebit()
    {
        // Arrange
        var (account, debit) = await SentAsync();

        // Act
        await ChangeNumberAsync(account, "987654321");
        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BankAccountStatus.Unverified, account.Status);
        Assert.True(debit.NeedsReview);
    }

    [Theory]
    [InlineData(false, BankDebitStatus.Canceled)]
    [InlineData(true, BankDebitStatus.Batched)]
    public async Task AfterACorrection_TheNextDebitNeedsANewAuthorization_UnlessTheSiteKeepsTheOldOne(bool keeps, BankDebitStatus expected)
    {
        // Arrange
        var (account, sent) = await SentAsync();

        _context.Settings.KeepAuthorizationAfterCorrection = keeps;

        var waiting = (await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2"), TestContext.Current.CancellationToken)).Debit;

        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);

        // Act
        await _context.CorrectAsync(sent, "C01", "987654321");
        await _context.Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = _context.Ach.Profiles.Entries.Single().ItemId }, TestContext.Current.CancellationToken);

        // Assert: the file has the corrected number.
        Assert.Equal((expected, keeps ? null : waiting.FailureReason), (waiting.Status, waiting.FailureReason));
        Assert.Equal(keeps ? ["6789", "4321"] : ["6789"], _context.Ach.Entries.Entries.Select(entry => entry.AccountNumberLastFour));
    }

    // Anyone who imports a file can write one, with an account number of their own.
    [Theory]
    [InlineData("C01", "987654321")]
    [InlineData("C03", "011000015   987654321")]
    public async Task ANumberCorrectedByAHandImport_NeedsANewAuthorization_WhateverTheSiteKeeps(string code, string correctedData)
    {
        // Arrange
        var (account, sent) = await SentAsync();

        _context.Settings.KeepAuthorizationAfterCorrection = true;

        var waiting = (await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2"), TestContext.Current.CancellationToken)).Debit;

        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);

        // Act
        await _context.CorrectAsync(sent, code, correctedData, isImportedByHand: true);
        await _context.Service.CreateFileAsync(new BankDebitFileRequest { OriginatorId = _context.Ach.Profiles.Entries.Single().ItemId }, TestContext.Current.CancellationToken);

        var next = await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, "3"), TestContext.Current.CancellationToken);

        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);

        // Assert: nothing goes to the new number, and what the bank had already goes on.
        Assert.Equal("4321", BankAccountNumbers.LastDigits(account));
        Assert.Equal((BankDebitStatus.Canceled, BankDebitFailure.AuthorizationRevoked), (waiting.Status, waiting.Failure));
        Assert.Equal((false, BankDebitFailure.AuthorizationRevoked), (next.Succeeded, next.Failure));
        Assert.Equal(["6789"], _context.Ach.Entries.Entries.Select(entry => entry.AccountNumberLastFour));
        Assert.False(sent.NeedsReview, sent.ReviewNote);
    }

    // Staff follow the manual: they set the account to unverified and check it again.
    [Theory]
    [InlineData(BankAccountStatus.Unverified, BankDebitStatus.Created)]
    [InlineData(BankAccountStatus.VerificationSent, BankDebitStatus.Created)]
    [InlineData(BankAccountStatus.Unverified, BankDebitStatus.Batched)]
    [InlineData(BankAccountStatus.VerificationSent, BankDebitStatus.Batched)]
    [InlineData(BankAccountStatus.Unverified, BankDebitStatus.Transmitted)]
    public async Task ADebitMadeAfterAHandImport_GoesOn_WhileTheAccountIsCheckedAgain(BankAccountStatus status, BankDebitStatus stage)
    {
        // Arrange: another account pays in the same file.
        var (account, debit) = await MadeAfterAHandImportAsync();
        var originator = _context.Ach.Profiles.Entries.Single();
        var other = (await _context.Service.CreateAsync(BankDebitsTestContext.Request(await _context.Ach.AccountAsync("555004321"), "3"), TestContext.Current.CancellationToken)).Debit;
        var isSent = stage == BankDebitStatus.Transmitted;
        var fileId = stage == BankDebitStatus.Created ? null : await _context.FileAsync(originator);

        if (isSent)
        {
            await _context.SendAsync(fileId);
        }

        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);

        // Act
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Unverified, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, status, cancellationToken: TestContext.Current.CancellationToken));

        if (stage == BankDebitStatus.Batched)
        {
            Assert.Contains("checked again", await CheckSendAsync(fileId), StringComparison.Ordinal);
        }

        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((isSent ? BankDebitStatus.Transmitted : BankDebitStatus.Created, false), (debit.Status, debit.NeedsReview));
        Assert.Equal((debit.Status, false), (other.Status, other.NeedsReview));

        if (isSent)
        {
            return;
        }

        // The other debit doesn't wait for the account.
        Assert.Contains("checked again", debit.WaitingReason, StringComparison.Ordinal);

        var next = await _context.FileAsync(originator);

        Assert.NotEqual(fileId, next);
        Assert.Equal((BankDebitStatus.Created, BankDebitStatus.Batched, next), (debit.Status, other.Status, other.Current.FileId));

        // Checked, it goes in a file once.
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Verified, "Called the bank", cancellationToken: TestContext.Current.CancellationToken));

        var last = await _context.FileAsync(originator);

        Assert.Equal((BankDebitStatus.Batched, last, 1), (debit.Status, debit.Current.FileId, debit.Presentments.Count));
        Assert.Equal(next, other.Current.FileId);
        Assert.Null(await CheckSendAsync(last));
    }

    // Once a person downloaded the file, the bank may have it.
    [Fact]
    public async Task ADebitInADownloadedFile_StaysInIt_WhileTheAccountIsCheckedAgain()
    {
        // Arrange
        var (account, debit) = await MadeAfterAHandImportAsync();
        var fileId = await _context.FileAsync(_context.Ach.Profiles.Entries.Single());

        Assert.NotNull(await _context.Ach.FileService.DownloadAsync(fileId, TestContext.Current.CancellationToken));

        // Act
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Unverified, cancellationToken: TestContext.Current.CancellationToken));
        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((BankDebitStatus.Batched, fileId, false), (debit.Status, debit.Current.FileId, debit.NeedsReview));
        await _context.SendAsync(fileId);
        Assert.Equal(BankDebitStatus.Transmitted, debit.Status);
    }

    [Fact]
    public async Task ADebitMadeAfterAHandImport_Ends_WhenAPersonEntersAnotherNumber()
    {
        // Arrange
        var (account, debit) = await MadeAfterAHandImportAsync();

        // Act
        await ChangeNumberAsync(account, "555000111");
        await _context.Service.StopAsync(account.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((BankDebitStatus.Canceled, BankDebitFailure.AccountUnusable), (debit.Status, debit.Failure));
    }

    [Fact]
    public async Task ANumberAPersonChangedBetweenTwoCorrections_NeedsANewAuthorization()
    {
        // Arrange
        var (account, _) = await SentAsync();

        _context.Settings.KeepAuthorizationAfterCorrection = true;

        // Act
        await ChangeNumberAsync(account, "555000111");
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Verified, "Called the bank", cancellationToken: TestContext.Current.CancellationToken));
        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);
        Assert.Empty(_context.Ach.Banking.Service.ApplyCorrection(account, null, "555000222", null));

        var result = await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(BankDebitFailure.AuthorizationRevoked, result.Failure);
    }

    [Fact]
    public async Task AFileWithTheNumbersFromBeforeACorrection_IsNotSent_AndItsDebitsGoInANewOne()
    {
        // Arrange: the correction is about an earlier debit.
        var (account, sent) = await SentAsync();

        _context.Settings.KeepAuthorizationAfterCorrection = true;

        var debit = (await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2"), TestContext.Current.CancellationToken)).Debit;
        var fileId = await _context.FileAsync(_context.Ach.Profiles.Entries.Single());

        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);
        await _context.CorrectAsync(sent, "C01", "987654321");

        // Act
        var refused = await _context.Ach.FileService.TransmitAsync(fileId, TestContext.Current.CancellationToken);

        await _context.Service.AdvanceAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Equal((BankDebitStatus.Created, false, (string)null), (debit.Status, debit.NeedsReview, debit.FailureReason));
        Assert.NotEqual(fileId, await _context.FileAsync(_context.Ach.Profiles.Entries.Single()));
        Assert.Equal("4321", _context.Ach.Entries.Entries[^1].AccountNumberLastFour);
    }

    // Why the file can't leave the site, or null.
    private async Task<string> CheckSendAsync(string fileId)
        => await _context.Ach.FileService.CheckSendAsync(await _context.Ach.FileService.FindByIdAsync(fileId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

    private async Task<(BankAccount Account, BankDebit Debit)> WaitingAsync()
    {
        var account = await _context.Ach.AccountAsync("123456789");

        _context.Authorize("6789");

        return (account, (await _context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken)).Debit);
    }

    // The payer signed again for the corrected number, and pays.
    private async Task<(BankAccount Account, BankDebit Debit)> MadeAfterAHandImportAsync()
    {
        var (account, sent) = await SentAsync();

        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);
        await _context.CorrectAsync(sent, "C01", "987654321", isImportedByHand: true);
        Assert.Equal((BankAccountStatus.Verified, true), (account.Status, account.NeedsCheckBeforePayout));
        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);
        _context.Authorizations.Authorizations.Clear();
        _context.Authorize("4321");

        var result = await _context.Service.CreateAsync(BankDebitsTestContext.Request(account, "2"), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(' ', result.Errors));

        return (account, result.Debit);
    }

    private async Task CorrectForAPayoutAsync(BankAccount account, bool changesTheNumber)
    {
        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);
        Assert.Empty(_context.Ach.Banking.Service.ApplyCorrection(account, null, changesTheNumber ? "987654321" : null, BankAccountKind.Savings));
        account.Corrections[^1].IsFromBank = true;
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Unverified, "The bank corrected the account.", cancellationToken: TestContext.Current.CancellationToken));
    }

    private async Task ChangeNumberAsync(BankAccount account, string number)
    {
        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddHours(1);
        Assert.Empty(_context.Ach.Banking.Service.ApplyNumbers(account, null, number));
        await _context.Ach.Banking.Manager.UpdateAsync(account, cancellationToken: TestContext.Current.CancellationToken);
    }

    private async Task<(BankAccount Account, BankDebit Debit)> SentAsync()
    {
        var account = await _context.Ach.AccountAsync("123456789");

        _context.Authorize("6789");

        var debit = (await _context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken)).Debit;

        await _context.SendAsync(await _context.FileAsync(await _context.Ach.OriginatorAsync()));

        return (account, debit);
    }

    private Task<BankDebitAdvanceResult> AdvanceOnAsync(int day)
    {
        _context.Ach.Banking.Now = new DateTime(2026, 11, day, 15, 0, 0, DateTimeKind.Utc);

        return _context.Service.AdvanceAsync(TestContext.Current.CancellationToken);
    }
}
