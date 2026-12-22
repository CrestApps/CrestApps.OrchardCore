using System.Globalization;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Banking;
using CrestApps.OrchardCore.Tests.Doubles;
using Moq;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// The amounts of small deposits can't be found by trying: every try counts, also those sent together, and the last wrong one
/// ends the check and the account.
/// </summary>
public sealed class BankAccountCheckServiceTests
{
    private readonly BankingTestContext _banking = new();
    private readonly InMemoryBankAccountCheckStore _checks = new();
    private readonly BankAccountCheckService _service;

    public BankAccountCheckServiceTests()
    {
        var clock = new Mock<IClock>();

        clock.SetupGet(entry => entry.UtcNow).Returns(() => _banking.Now);
        _service = new BankAccountCheckService(
            _checks,
            _banking.Manager,
            _banking.Service,
            _banking.Protector,
            new KeyedDistributedLock(),
            Mock.Of<ISession>(),
            clock.Object,
            RecipeRoundTrip.Localizer<BankAccountCheckService>());
    }

    [Theory]
    [InlineData(12, 34)]
    [InlineData(34, 12)]
    public async Task ConfirmAsync_WithBothAmountsInAnyOrder_VerifiesTheAccount(int first, int second)
    {
        // Arrange
        var account = await CheckedAsync();

        // Act
        var result = await _service.ConfirmAsync(account.ItemId, first / 100m, second / 100m, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(BankAccountStatus.Verified, account.Status);
    }

    [Theory]
    [InlineData(12, 12)]
    [InlineData(34, 34)]
    [InlineData(12, 33)]
    public async Task ConfirmAsync_WithOneRightAmount_SaysOnlyThatTheyDoNotMatch(int first, int second)
    {
        // Arrange
        var account = await CheckedAsync();
        var bothWrong = await _service.ConfirmAsync(account.ItemId, 0.01m, 0.02m, TestContext.Current.CancellationToken);

        // Act
        var result = await _service.ConfirmAsync(account.ItemId, first / 100m, second / 100m, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(bothWrong.Message, result.Message);
        Assert.Equal(BankAccountStatus.VerificationSent, account.Status);
    }

    [Fact]
    public async Task ConfirmAsync_AfterTheLastWrongTry_FailsTheAccount_AndTheRightAmountsNoLongerHelp()
    {
        // Arrange
        var account = await CheckedAsync();

        // Act
        for (var tries = 0; tries < 3; tries++)
        {
            Assert.False((await _service.ConfirmAsync(account.ItemId, 0.01m, 0.02m, TestContext.Current.CancellationToken)).Succeeded);
        }

        var late = await _service.ConfirmAsync(account.ItemId, 0.12m, 0.34m, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(late.Succeeded);
        Assert.Equal(BankAccountStatus.Failed, account.Status);
    }

    [Fact]
    public async Task ConfirmAsync_WithManyTriesTogether_CountsEachOfThem()
    {
        // Arrange
        var account = await CheckedAsync();

        // Act
        await Task.WhenAll(Enumerable.Range(1, 20).Select(cents => Task.Run(() => _service.ConfirmAsync(account.ItemId, cents / 100m, 0.99m, TestContext.Current.CancellationToken))));

        // Assert
        Assert.Equal(3, Assert.Single(_checks.Entries).Tries);
        Assert.Equal(BankAccountStatus.Failed, account.Status);
    }

    [Fact]
    public async Task ConfirmAsync_AfterTheTimeIsOver_DoesNotVerify()
    {
        // Arrange
        var account = await CheckedAsync();

        _banking.Now = _banking.Now.AddDays(15);

        // Act
        var result = await _service.ConfirmAsync(account.ItemId, 0.12m, 0.34m, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(BankAccountStatus.VerificationSent, account.Status);
    }

    [Theory]
    [InlineData(13, BankAccountCheckStatus.Sending)]
    [InlineData(15, BankAccountCheckStatus.Expired)]
    public async Task GetStateAsync_WhenTheDepositsAreNeverSent_EndsTheCheck(int days, BankAccountCheckStatus expected)
    {
        // Arrange
        var account = await CheckedAsync();
        var check = _checks.Entries.Single();

        check.Status = BankAccountCheckStatus.Sending;
        check.SentUtc = null;
        check.ExpiresUtc = check.CreatedUtc.AddDays(14);
        _banking.Now = _banking.Now.AddDays(days);

        // Act
        var state = await _service.GetStateAsync(account, TestContext.Current.CancellationToken);

        // Assert: the payer can ask for new deposits.
        Assert.Equal(expected, state.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmAsync_AfterTheNumberChanged_VerifiesOnlyACorrectionOfTheBank(bool isCorrection)
    {
        // Arrange: the bank answers a deposit with the right number of the account.
        var account = await CheckedAsync();

        _banking.Now = _banking.Now.AddDays(2);
        Assert.Empty(isCorrection
            ? _banking.Service.ApplyCorrection(account, null, "987654321", null)
            : _banking.Service.ApplyNumbers(account, null, "987654321"));
        account.Status = BankAccountStatus.VerificationSent;

        // Act
        var result = await _service.ConfirmAsync(account.ItemId, 0.12m, 0.34m, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(isCorrection, result.Succeeded);
    }

    // The deposits went to the number from before the correction.
    [Fact]
    public async Task ConfirmAsync_AfterACorrectionImportedByHand_StillLetsNoMoneyGoToTheNewNumber()
    {
        // Arrange
        var account = await CheckedAsync();

        _banking.Now = _banking.Now.AddDays(2);
        Assert.Empty(_banking.Service.ApplyCorrection(account, null, "987654321", null));
        account.NeedsCheckBeforePayout = true;

        // Act
        var result = await _service.ConfirmAsync(account.ItemId, 0.12m, 0.34m, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal((BankAccountStatus.Verified, false), (account.Status, account.CanReceivePayments()));
    }

    // The amounts are kept without even a hint of them.
    private async Task<BankAccount> CheckedAsync()
    {
        var account = await _banking.CreateAsync("123456789", new PartyRef("Contact", "pat"));

        account.Status = BankAccountStatus.VerificationSent;
        await _checks.CreateAsync(new BankAccountCheck
        {
            ItemId = "check-1",
            BankAccountId = account.ItemId,
            NumberVersion = BankAccountCheckService.VersionOf(account),
            AccountKey = "key",
            Status = BankAccountCheckStatus.Sent,
            MaxTries = 3,
            Amounts = [.. new[] { 12, 34 }.Select(cents => _banking.Protector.Protect(BankDebitsConstants.CheckAmountPurpose, cents.ToString(CultureInfo.InvariantCulture), visibleCharacters: 0))],
            CreatedUtc = _banking.Now,
            SentUtc = _banking.Now,
            ExpiresUtc = _banking.Now.AddDays(14),
        });
        Assert.All(_checks.Entries.Single().Amounts, amount => Assert.True(string.IsNullOrEmpty(amount.Hint)));

        return account;
    }
}
