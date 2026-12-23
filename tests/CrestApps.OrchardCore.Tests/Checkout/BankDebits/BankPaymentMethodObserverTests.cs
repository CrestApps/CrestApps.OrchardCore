using CrestApps.Core;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Checkout.BankDebits.Models;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Checkout.BankDebits;

/// <summary>
/// An authorization names the payment method of a bank account, so an account whose old authorization no longer counts gets
/// a new payment method.
/// </summary>
public sealed class BankPaymentMethodObserverTests
{
    private static readonly PartyRef _owner = new("Account", "1");

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, true)]
    public async Task ACorrectedNumber_KeepsThePaymentMethod_OnlyWhenTheBankSentItAndTheSiteKeepsAuthorizations(bool isFromBank, bool keeps, bool isReplaced)
    {
        // Arrange
        var account = Account(BankAccountStatus.Verified);

        account.Corrections.Add(new BankAccountCorrection { NumbersChanged = true, IsFromBank = isFromBank });

        // Act
        var store = await ChangeAsync(account, hasMethod: true, keeps, BankAccountChangeKind.NumberChanged);

        // Assert
        store.Verify(entry => entry.RenewIdAsync(_owner, "method-1", It.IsAny<CancellationToken>()), isReplaced ? Times.Once() : Times.Never());
        store.Verify(entry => entry.RemoveAsync(_owner, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
        store.Verify(entry => entry.SaveAsync(_owner, It.IsAny<SavedPaymentMethod>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), isReplaced ? Times.Once() : Times.Never());
    }

    // The authorization the payer signed names the payment method, so it has to be the same one after the check.
    [Theory]
    [InlineData(BankAccountStatus.Unverified, true)]
    [InlineData(BankAccountStatus.VerificationSent, true)]
    [InlineData(BankAccountStatus.Verified, false)]
    public async Task AnAccountThatIsOnlyCheckedAgain_KeepsItsPaymentMethod_ThatCantBeChargedMeanwhile(BankAccountStatus status, bool isSuspended)
    {
        // Act
        var store = await ChangeAsync(Account(status), hasMethod: true, keeps: false, BankAccountChangeKind.StatusChanged);

        // Assert
        store.Verify(entry => entry.RemoveAsync(_owner, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
        store.Verify(entry => entry.SaveAsync(_owner, It.Is<SavedPaymentMethod>(method => method.PaymentMethodReference == "bank-1" && method.IsSuspended == isSuspended), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once());
    }

    [Theory]
    [InlineData(BankAccountStatus.Unverified)]
    [InlineData(BankAccountStatus.VerificationSent)]
    public async Task AnAccountThatWasNeverVerified_GetsNoPaymentMethod(BankAccountStatus status)
    {
        // Act
        var store = await ChangeAsync(Account(status), hasMethod: false, keeps: false, BankAccountChangeKind.StatusChanged);

        // Assert
        store.Verify(entry => entry.SaveAsync(_owner, It.IsAny<SavedPaymentMethod>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    // The payer signed for the numbers they saw, or the account is of no use any more.
    [Theory]
    [InlineData(BankAccountStatus.Unverified, BankAccountChangeKind.NumberChanged)]
    [InlineData(BankAccountStatus.VerificationSent, BankAccountChangeKind.NumberChanged)]
    [InlineData(BankAccountStatus.Failed, BankAccountChangeKind.StatusChanged)]
    [InlineData(BankAccountStatus.Closed, BankAccountChangeKind.StatusChanged)]
    [InlineData(BankAccountStatus.Verified, BankAccountChangeKind.Deleted)]
    public async Task OtherNumbersOrAnAccountOutOfUse_TakeThePaymentMethodAway(BankAccountStatus status, BankAccountChangeKind kind)
    {
        // Act
        var store = await ChangeAsync(Account(status), hasMethod: true, keeps: true, kind, BankAccountChangeKind.StatusChanged);

        // Assert
        store.Verify(entry => entry.RemoveAsync(_owner, "method-1", It.IsAny<CancellationToken>()), Times.Once());
        store.Verify(entry => entry.SaveAsync(_owner, It.IsAny<SavedPaymentMethod>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    private static BankAccount Account(BankAccountStatus status)
    {
        var account = new BankAccount { ItemId = "bank-1", Owner = _owner, Status = status };

        account.Put(new BankPaymentAccount { Owner = _owner, WasAddedToPay = true });

        return account;
    }

    private static async Task<Mock<ISavedPaymentMethodStore>> ChangeAsync(BankAccount account, bool hasMethod, bool keeps, params BankAccountChangeKind[] kinds)
    {
        var store = new Mock<ISavedPaymentMethodStore>();

        store.Setup(entry => entry.ListAsync(_owner, It.IsAny<CancellationToken>())).ReturnsAsync(!hasMethod ? [] :
        [
            new CustomerPaymentMethod
            {
                ItemId = "method-1",
                Owner = _owner,
                PaymentMethod = new SavedPaymentMethod { ProviderKey = CheckoutBankDebitsConstants.ProviderKey, PaymentMethodReference = account.ItemId },
            },
        ]);

        var site = new SiteSettings();
        var siteService = new Mock<ISiteService>();

        site.Put(new BankDebitSettings { KeepAuthorizationAfterCorrection = keeps });
        siteService.Setup(entry => entry.GetSiteSettingsAsync()).ReturnsAsync(site);

        await new BankPaymentMethodObserver(new BankPaymentMethods(store.Object), siteService.Object).OnChangedAsync(
            new BankAccountChange { Account = account, Kinds = [.. kinds] },
            TestContext.Current.CancellationToken);

        return store;
    }
}
