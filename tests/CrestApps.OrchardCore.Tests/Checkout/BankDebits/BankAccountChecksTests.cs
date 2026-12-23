using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.BankDebits;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Checkout.BankDebits;

/// <summary>
/// What waits for the check of a bank account: payment methods learn what changed while the feature was off, and staff hear once
/// about a debit that waits too long.
/// </summary>
public sealed class BankAccountChecksTests
{
    private readonly BankDebitsTestContext _context = new();
    private readonly Mock<ISavedPaymentMethodStore> _store = new();
    private readonly List<PaymentIssue> _issues = [];

    [Theory]
    [InlineData(BankAccountStatus.Verified, true, false)]
    [InlineData(BankAccountStatus.Unverified, false, true)]
    [InlineData(BankAccountStatus.VerificationSent, false, true)]
    public async Task UpdateMethodAsync_AfterTheAccountChangedWhileTheFeatureWasOff_SaysWhatTheAccountSays(BankAccountStatus status, bool wasSuspended, bool isSuspended)
    {
        // Arrange
        await KeepMethodAsync(status, wasSuspended);

        // Act
        var outdated = await Checks().ListOutdatedAsync(TestContext.Current.CancellationToken);
        var changed = await Checks().UpdateMethodAsync("method-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["method-1"], outdated);
        Assert.True(changed);
        _store.Verify(store => store.SaveAsync(BankDebitsTestContext.Payer, It.Is<SavedPaymentMethod>(method => method.IsSuspended == isSuspended), It.IsAny<string>(), "user-1", It.IsAny<CancellationToken>()), Times.Once());
        _store.Verify(store => store.RemoveAsync(It.IsAny<PartyRef>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Theory]
    [InlineData(BankAccountStatus.Failed, false)]
    [InlineData(BankAccountStatus.Closed, false)]
    [InlineData(BankAccountStatus.Verified, true)]
    public async Task UpdateMethodAsync_ForAnAccountThatPaysForNobodyAnyMore_RemovesTheMethod(BankAccountStatus status, bool hasOtherOwner)
    {
        // Arrange
        var account = await KeepMethodAsync(status, isSuspended: false);

        if (hasOtherOwner)
        {
            account.Owner = new PartyRef("Contact", "sam");
        }

        // Act
        var changed = await Checks().UpdateMethodAsync("method-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(changed);
        _store.Verify(store => store.RemoveAsync(BankDebitsTestContext.Payer, "method-1", It.IsAny<CancellationToken>()), Times.Once());
    }

    [Theory]
    [InlineData(BankAccountStatus.Verified, false)]
    [InlineData(BankAccountStatus.Unverified, true)]
    public async Task AMethodThatSaysWhatItsAccountSays_IsLeftAlone(BankAccountStatus status, bool isSuspended)
    {
        // Arrange
        await KeepMethodAsync(status, isSuspended);

        // Act
        var outdated = await Checks().ListOutdatedAsync(TestContext.Current.CancellationToken);
        var changed = await Checks().UpdateMethodAsync("method-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(outdated);
        Assert.False(changed);
    }

    [Fact]
    public async Task ReportWaitingAsync_AfterAWeek_RecordsOneIssueForTheDebit_AlsoOnceSomebodyClosedIt()
    {
        // Arrange
        await WaitingDebitAsync();

        // Act and assert
        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddDays(6);
        Assert.Equal(0, await Checks().ReportWaitingAsync(TestContext.Current.CancellationToken));

        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddDays(1);
        Assert.Equal(1, await Checks().ReportWaitingAsync(TestContext.Current.CancellationToken));
        _issues[0].Status = PaymentIssueStatus.Resolved;
        Assert.Equal(0, await Checks().ReportWaitingAsync(TestContext.Current.CancellationToken));

        var issue = Assert.Single(_issues);
        var debit = Assert.Single(_context.Store.Entries);

        Assert.Equal((PaymentIssueKinds.AutoChargeFailed, "1", debit.ItemId, debit.Amount), (issue.Kind, issue.ReferenceId, issue.ProviderReference, issue.Amount));
        Assert.Contains("Invoice 1", issue.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BankAccountStatus.Verified, BankDebitStatus.Created, "Transaction")]
    [InlineData(BankAccountStatus.Unverified, BankDebitStatus.Transmitted, "Transaction")]
    [InlineData(BankAccountStatus.Unverified, BankDebitStatus.Created, "Other")]
    public async Task ReportWaitingAsync_ForADebitThatWaitsForNoCheckOrIsNotAPayment_RecordsNothing(BankAccountStatus accountStatus, BankDebitStatus status, string sourceKind)
    {
        // Arrange
        var account = await WaitingDebitAsync();
        var debit = Assert.Single(_context.Store.Entries);

        debit.Status = status;
        debit.Source = new RecordRef(sourceKind, "1");
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, accountStatus, cancellationToken: TestContext.Current.CancellationToken));
        _context.Ach.Banking.Now = _context.Ach.Banking.Now.AddDays(30);

        // Act
        var reported = await Checks().ReportWaitingAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, reported);
        Assert.Empty(_issues);
    }

    private async Task<BankAccount> WaitingDebitAsync()
    {
        var account = await _context.Ach.AccountAsync("123456789");

        _context.Authorize("6789");
        Assert.True((await _context.Service.CreateAsync(BankDebitsTestContext.Request(account), TestContext.Current.CancellationToken)).Succeeded);
        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Unverified, cancellationToken: TestContext.Current.CancellationToken));

        return account;
    }

    private async Task<BankAccount> KeepMethodAsync(BankAccountStatus status, bool isSuspended)
    {
        var account = await _context.Ach.Banking.CreateAsync("123456789", BankDebitsTestContext.Payer);

        Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, status, cancellationToken: TestContext.Current.CancellationToken));

        var method = new CustomerPaymentMethod
        {
            ItemId = "method-1",
            Owner = BankDebitsTestContext.Payer,
            AddedById = "user-1",
            PaymentMethod = new SavedPaymentMethod { ProviderKey = CheckoutBankDebitsConstants.ProviderKey, PaymentMethodReference = account.ItemId, IsSuspended = isSuspended },
        };

        _store.Setup(store => store.ListByProviderAsync(CheckoutBankDebitsConstants.ProviderKey, 1, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([method]);
        _store.Setup(store => store.FindByIdAsync("method-1", It.IsAny<CancellationToken>())).ReturnsAsync(method);

        return account;
    }

    private BankAccountChecks Checks()
    {
        var issues = new Mock<IPaymentIssueStore>();
        var recorder = new Mock<IPaymentIssueRecorder>();
        var clock = new Mock<IClock>();

        issues.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_issues.FirstOrDefault(issue => issue.ItemId == id)));
        recorder.Setup(entry => entry.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => _issues.Add(issue))
            .ReturnsAsync(true);
        clock.SetupGet(entry => entry.UtcNow).Returns(() => _context.Ach.Banking.Now);

        return new BankAccountChecks(
            _context.Ach.Banking.Store,
            _store.Object,
            new BankPaymentMethods(_store.Object),
            _context.Store,
            issues.Object,
            recorder.Object,
            clock.Object,
            RecipeRoundTrip.Localizer<BankAccountChecks>());
    }
}
