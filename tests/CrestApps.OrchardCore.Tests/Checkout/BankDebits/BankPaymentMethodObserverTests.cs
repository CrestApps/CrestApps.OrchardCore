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
        var account = new BankAccount { ItemId = "bank-1", Owner = _owner, Status = BankAccountStatus.Verified };

        account.Put(new BankPaymentAccount { Owner = _owner, WasAddedToPay = true });
        account.Corrections.Add(new BankAccountCorrection { NumbersChanged = true, IsFromBank = isFromBank });

        var store = new Mock<ISavedPaymentMethodStore>();

        store.Setup(entry => entry.ListAsync(_owner, It.IsAny<CancellationToken>())).ReturnsAsync(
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

        // Act
        await new BankPaymentMethodObserver(new BankPaymentMethods(store.Object), siteService.Object).OnChangedAsync(
            new BankAccountChange { Account = account, Kinds = [BankAccountChangeKind.NumberChanged] },
            TestContext.Current.CancellationToken);

        // Assert
        store.Verify(entry => entry.RemoveAsync(_owner, "method-1", It.IsAny<CancellationToken>()), isReplaced ? Times.Once() : Times.Never());
        store.Verify(entry => entry.SaveAsync(_owner, It.IsAny<SavedPaymentMethod>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), isReplaced ? Times.Once() : Times.Never());
    }
}
