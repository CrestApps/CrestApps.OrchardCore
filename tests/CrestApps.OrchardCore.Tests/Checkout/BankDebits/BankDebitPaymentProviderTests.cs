using System.Security.Claims;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.BankDebits;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Checkout.BankDebits;

/// <summary>
/// The bank account as a payment method of Checkout: one debit for one payment however often it is asked, an answer that is
/// never better than what the bank said, and a cancellation only while no file holds the debit.
/// </summary>
public sealed class BankDebitPaymentProviderTests
{
    private readonly BankDebitsTestContext _context = new();
    private readonly Mock<ISavedPaymentMethodStore> _methods = new();
    private readonly DefaultHttpContext _httpContext = new();

    [Fact]
    public async Task BeginAsync_AskedAgainForTheSamePayment_FindsTheFirstDebit()
    {
        // Arrange
        var provider = await ProviderAsync();
        var begin = Begin();

        // Act
        var first = await provider.BeginAsync(begin, TestContext.Current.CancellationToken);
        var second = await provider.BeginAsync(begin, TestContext.Current.CancellationToken);

        // Assert
        var debit = Assert.Single(_context.Store.Entries);

        Assert.True(first.Succeeded, first.ErrorMessage);
        Assert.Equal((true, debit.ItemId), (second.Succeeded, second.ProviderReference));
        Assert.Equal(debit.ItemId, first.ProviderReference);
        Assert.NotNull(begin.Attempt.SettlingUtc);
    }

    [Fact]
    public async Task BeginAsync_WithoutAnAuthorization_IsAFinalNo()
    {
        // Arrange
        var provider = await ProviderAsync(authorize: false);

        // Act
        var result = await provider.BeginAsync(Begin(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((false, true, false), (result.Succeeded, result.Declined, result.OutcomeUnknown));
        Assert.Equal(PaymentFailureKinds.AuthorizationRevoked, result.FailureKind);
        Assert.Empty(_context.Store.Entries);
    }

    // A final no would end automatic collection. The payment method doesn't know yet when the account changed while the
    // feature was off.
    [Theory]
    [InlineData(BankAccountStatus.Unverified, true)]
    [InlineData(BankAccountStatus.VerificationSent, true)]
    [InlineData(BankAccountStatus.Unverified, false)]
    public async Task BeginAsync_WhileTheAccountIsCheckedAgain_MakesNoDebit_AndIsNoDecline(BankAccountStatus status, bool isSuspended)
    {
        // Arrange
        var provider = await ProviderAsync(isSuspended: isSuspended, status: status);

        // Act
        var result = await provider.BeginAsync(Begin(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((false, false, false), (result.Succeeded, result.Declined, result.OutcomeUnknown));
        Assert.Empty(_context.Store.Entries);
    }

    [Fact]
    public async Task BeginAsync_ForAnAccountThatWasVerifiedWhileTheFeatureWasOff_MakesTheDebit()
    {
        // Arrange
        var provider = await ProviderAsync(isSuspended: true);

        // Act
        var result = await provider.BeginAsync(Begin(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Single(_context.Store.Entries);
    }

    [Fact]
    public async Task BeginAsync_ByAPersonWhoDoesNotPayForTheParty_TakesNothing()
    {
        // Arrange: the person names the payer's own payment method.
        var provider = await ProviderAsync();
        var begin = Begin(new Dictionary<string, string> { [CheckoutBankDebitsConstants.PaymentMethodDataKey] = BankDebitsTestContext.MethodId });

        _httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "sam")], "test"));

        // Act
        var result = await provider.BeginAsync(begin, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(_context.Store.Entries);
    }

    [Fact]
    public async Task VerifyAsync_SaysPaid_OnlyOnceTheDebitCleared()
    {
        // Arrange
        var provider = await ProviderAsync();
        var begin = Begin();
        var verify = new VerifyPaymentContext { Session = begin.Session, Attempt = begin.Attempt };

        // Act and assert
        Assert.Equal(PaymentStatus.Unknown, (await provider.VerifyAsync(verify, TestContext.Current.CancellationToken)).Status);

        await provider.BeginAsync(begin, TestContext.Current.CancellationToken);

        foreach (var (status, expected) in new[]
        {
            (BankDebitStatus.Created, PaymentStatus.Processing),
            (BankDebitStatus.Batched, PaymentStatus.Processing),
            (BankDebitStatus.Transmitted, PaymentStatus.Processing),
            (BankDebitStatus.Settling, PaymentStatus.Processing),
            (BankDebitStatus.Cleared, PaymentStatus.Succeeded),
            (BankDebitStatus.Returned, PaymentStatus.Failed),
            (BankDebitStatus.Canceled, PaymentStatus.Failed),
        })
        {
            _context.Store.Entries.Single().Status = status;
            Assert.Equal(expected, (await provider.VerifyAsync(verify, TestContext.Current.CancellationToken)).Status);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelAsync_CancelsOnlyADebitThatIsInNoFile(bool voidOnly)
    {
        // Arrange
        var provider = await ProviderAsync();
        var begin = Begin();
        var cancel = new CancelPaymentContext { Session = begin.Session, Attempt = begin.Attempt, VoidOnly = voidOnly };

        await provider.BeginAsync(begin, TestContext.Current.CancellationToken);
        await _context.FileAsync(await _context.Ach.OriginatorAsync());

        // Act
        var inFile = await provider.CancelAsync(cancel, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((false, true), (inFile.Succeeded, inFile.IsPending));
        Assert.Equal(BankDebitStatus.Batched, _context.Store.Entries.Single().Status);
    }

    [Fact]
    public async Task CancelAsync_OfAWaitingDebit_TakesNothing()
    {
        // Arrange
        var provider = await ProviderAsync();
        var begin = Begin();

        await provider.BeginAsync(begin, TestContext.Current.CancellationToken);

        // Act
        var result = await provider.CancelAsync(new CancelPaymentContext { Session = begin.Session, Attempt = begin.Attempt, VoidOnly = true }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(BankDebitStatus.Canceled, _context.Store.Entries.Single().Status);
    }

    [Theory]
    [InlineData("/my-invoices/1", "/my-invoices/1")]
    [InlineData("~/my-invoices/1", "/tenant/my-invoices/1")]
    public async Task BeginAsync_WithThePayerThere_SendsThemBackToWhatTheyPaid(string returnUrl, string expected)
    {
        // Arrange: the payment was begun already, so the answer only repeats it.
        var provider = await ProviderAsync();
        var begin = Begin();

        await provider.BeginAsync(begin, TestContext.Current.CancellationToken);
        _httpContext.Request.PathBase = "/tenant";
        begin.Session.Put(new CheckoutReturnInfo { ReturnUrl = returnUrl });
        begin.ProviderData = new Dictionary<string, string>();

        // Act
        var result = await provider.BeginAsync(begin, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, result.RedirectUrl);
    }

    private static BeginPaymentContext Begin(Dictionary<string, string> data = null)
        => new()
        {
            Session = new CheckoutSession
            {
                SettlesExistingBalance = true,
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = "1",
            },
            Attempt = new PaymentAttempt
            {
                ItemId = "attempt-1",
                ProviderKey = CheckoutBankDebitsConstants.ProviderKey,
                IdempotencyKey = "attempt-key-1",
                ExpectedAmount = 100m,
                Currency = "USD",
            },
            ProviderData = data,
        };

    // Begin without data is a charge without anyone there.
    private async Task<OffSessionProvider> ProviderAsync(bool authorize = true, bool isSuspended = false, BankAccountStatus status = BankAccountStatus.Verified)
    {
        var account = await _context.Ach.AccountAsync("123456789");
        var transaction = new Transaction { ItemId = "1", Currency = "USD", Title = "Invoice 1" };
        var transactions = new Mock<ITransactionManager>();

        transaction.SetPayer(BankDebitsTestContext.Payer);
        transactions.Setup(manager => manager.FindByIdAsync("1", It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult(transaction));
        _methods.Setup(store => store.ListAsync(BankDebitsTestContext.Payer, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new CustomerPaymentMethod
            {
                ItemId = BankDebitsTestContext.MethodId,
                OwnerKind = BankDebitsTestContext.Payer.Kind,
                OwnerId = BankDebitsTestContext.Payer.Id,
                PaymentMethod = new SavedPaymentMethod
                {
                    ProviderKey = CheckoutBankDebitsConstants.ProviderKey,
                    PaymentMethodReference = account.ItemId,
                    Brand = "Bank account",
                    Last4 = "6789",
                    IsSuspended = isSuspended,
                },
            },
        ]);

        if (authorize)
        {
            _context.Authorize("6789");
        }

        if (status != BankAccountStatus.Verified)
        {
            Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Unverified, cancellationToken: TestContext.Current.CancellationToken));
            Assert.True(await _context.Ach.Banking.Service.ChangeStatusAsync(account, status, cancellationToken: TestContext.Current.CancellationToken));
        }

        var clock = new Mock<IClock>();
        clock.SetupGet(entry => entry.UtcNow).Returns(() => _context.Ach.Banking.Now);

        var access = new PartyPaymentMethodsAccess(new FakeAuthorizationService((permission, _) => permission.Name == CheckoutPermissions.ManageOwnPaymentMethods.Name));
        var payments = new BankDebitPayments(transactions.Object, null, access, new BankPaymentMethods(_methods.Object), Mock.Of<IPartyDirectory>());
        var issues = new BankAuthorizationIssues(Mock.Of<IPaymentIssueStore>(), Mock.Of<IPaymentIssueRecorder>(), RecipeRoundTrip.Localizer<BankAuthorizationIssues>());

        return new OffSessionProvider(
            new BankDebitPaymentProvider(_context.Service, payments, null, issues, _context.Ach.Banking.Manager, Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == _httpContext), null, clock.Object, RecipeRoundTrip.Localizer<BankDebitPaymentProvider>()),
            account);
    }

    /// <summary>
    /// The provider, whose charges without data name the payer's bank account as the server does.
    /// </summary>
    private sealed class OffSessionProvider(BankDebitPaymentProvider provider, BankAccount account)
    {
        public Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken)
        {
            context.ProviderData ??= CheckoutPaymentDataKeys.ForOffSessionCharge(new SavedPaymentMethod { PaymentMethodReference = account.ItemId });

            return provider.BeginAsync(context, cancellationToken);
        }

        public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken)
            => provider.VerifyAsync(context, cancellationToken);

        public Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken)
            => provider.CancelAsync(context, cancellationToken);
    }
}
