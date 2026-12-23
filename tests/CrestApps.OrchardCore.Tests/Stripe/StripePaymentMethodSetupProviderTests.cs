using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// An account's admin adds a card on Stripe's own page, and what Stripe kept is trusted only when Stripe says the setup was
/// begun for the same owner by the same user.
/// </summary>
public sealed class StripePaymentMethodSetupProviderTests
{
    private const string ReturnUrl = "https://shop.test/account/billing/Account/account-1/payment-methods/added?state=abc";

    private static readonly PartyRef _account = new(PartyKinds.Account, "account-1");

    private readonly Mock<IStripePaymentMethodSetupService> _setups = new();
    private readonly Mock<IStripeCustomerService> _customers = new();
    private readonly Mock<IStripeWalletService> _wallet = new();
    private readonly Mock<ISavedPaymentMethodStore> _store = new();
    private readonly Mock<IStripePartyCustomerStore> _partyCustomers = new();
    private CreatePaymentMethodSetupRequest _begun;
    private CreateCustomerRequest _customerRequest;

    public StripePaymentMethodSetupProviderTests()
    {
        _setups
            .Setup(service => service.CreateAsync(It.IsAny<CreatePaymentMethodSetupRequest>()))
            .Callback((CreatePaymentMethodSetupRequest request) => _begun = request)
            .ReturnsAsync(new CreatePaymentMethodSetupResponse { Id = "cs_1", Url = "https://checkout.stripe.com/c/pay/cs_1" });
        _customers
            .Setup(service => service.CreateAsync(It.IsAny<CreateCustomerRequest>()))
            .Callback((CreateCustomerRequest request) => _customerRequest = request)
            .ReturnsAsync(new CreateCustomerResponse { CustomerId = "cus_new" });
        _store
            .Setup(store => store.ListAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }

    [Fact]
    public async Task BeginSetupAsync_SendsThePersonToStripe_WithACustomerForTheAccount()
    {
        // Act
        var result = await Provider().BeginSetupAsync(Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_1", result.RedirectUrl);
        Assert.False(result.Succeeded);
        Assert.Equal("cus_new", _begun.CustomerId);
        Assert.Equal(ReturnUrl + "&session_id={CHECKOUT_SESSION_ID}", _begun.SuccessUrl);
        Assert.Equal((PartyKinds.Account, "account-1", "user-1"), (_begun.Metadata["owner_kind"], _begun.Metadata["owner_id"], _begun.Metadata["user_id"]));
        Assert.Equal(("Fabrikam", "ap@fabrikam.test"), (_customerRequest.Name, _customerRequest.Email));
        Assert.NotNull(_customerRequest.IdempotencyKey);
    }

    [Theory]
    [InlineData(true, "cus_kept")]
    [InlineData(false, "cus_new")]
    public async Task BeginSetupAsync_KeepsTheAccountsCards_OnTheCustomerItHas_WhileStripeKnowsIt(bool known, string expected)
    {
        // Arrange
        _store
            .Setup(store => store.ListAsync(_account, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new CustomerPaymentMethod { PaymentMethod = new SavedPaymentMethod { ProviderKey = "test", CustomerReference = "cus_of_another_provider" } },
                new CustomerPaymentMethod { PaymentMethod = new SavedPaymentMethod { ProviderKey = StripeConstants.ProcessorKey, CustomerReference = "cus_kept" } },
            ]);
        _customers.Setup(service => service.GetAsync("cus_kept")).ReturnsAsync(known ? new CustomerResponse { Id = "cus_kept" } : null);

        // Act
        await Provider().BeginSetupAsync(Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, _begun.CustomerId);
    }

    [Fact]
    public async Task BeginSetupAsync_UsesTheCustomerRemembered_AlsoWhenNoCardIsLeft()
    {
        // Arrange: the account removed every card.
        _partyCustomers.Setup(store => store.FindAsync(_account, false, It.IsAny<CancellationToken>())).ReturnsAsync("cus_remembered");
        _customers.Setup(service => service.GetAsync("cus_remembered")).ReturnsAsync(new CustomerResponse { Id = "cus_remembered" });

        // Act
        await Provider().BeginSetupAsync(Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("cus_remembered", _begun.CustomerId);
        Assert.Null(_customerRequest);
    }

    [Fact]
    public async Task BeginSetupAsync_AfterGoingLive_MakesALiveCustomer_AndNeverAsksForTheTestOne()
    {
        // Arrange: a card and a customer of the time the site was tested.
        _partyCustomers.Setup(store => store.FindAsync(_account, false, It.IsAny<CancellationToken>())).ReturnsAsync("cus_test");
        _store
            .Setup(store => store.ListAsync(_account, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CustomerPaymentMethod { PaymentMethod = new SavedPaymentMethod { ProviderKey = StripeConstants.ProcessorKey, CustomerReference = "cus_test", GatewayMode = GatewayMode.Testing } }]);

        // Act
        await Provider(isLive: true).BeginSetupAsync(Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("cus_new", _begun.CustomerId);
        _customers.Verify(service => service.GetAsync(It.IsAny<string>()), Times.Never);
        _partyCustomers.Verify(store => store.SaveAsync(_account, true, "cus_new", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BeginSetupAsync_ForACustomerDeletedAtStripe_AsksForANewOne_WithAnotherKey()
    {
        // Arrange
        await Provider().BeginSetupAsync(Context(), TestContext.Current.CancellationToken);
        var firstKey = _customerRequest.IdempotencyKey;
        _partyCustomers.Setup(store => store.FindAsync(_account, false, It.IsAny<CancellationToken>())).ReturnsAsync("cus_deleted");

        // Act: Stripe no longer knows it.
        await Provider().BeginSetupAsync(Context(), TestContext.Current.CancellationToken);

        // Assert: the same key would give the deleted customer back.
        Assert.Equal("cus_new", _begun.CustomerId);
        Assert.NotEqual(firstKey, _customerRequest.IdempotencyKey);
    }

    [Fact]
    public async Task BeginSetupAsync_ForAUser_UsesTheirWalletsCustomer()
    {
        // Arrange
        _wallet.Setup(service => service.EnsureCustomerAsync("user-1", It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync("cus_wallet");

        // Act
        await Provider().BeginSetupAsync(Context(new PartyRef(PartyKinds.User, "user-1")), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("cus_wallet", _begun.CustomerId);
        Assert.Null(_customerRequest);
    }

    [Fact]
    public async Task BeginSetupAsync_WithoutStripeKeys_SaysSo_AndCallsNothing()
    {
        // Act
        var result = await Provider(apiKey: null).BeginSetupAsync(Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEmpty(result.ErrorMessage);
        Assert.Null(_begun);
        Assert.Null(_customerRequest);
    }

    [Fact]
    public async Task BeginSetupAsync_WhenStripeFails_ShowsNoneOfStripesError()
    {
        // Arrange
        _setups.Setup(service => service.CreateAsync(It.IsAny<CreatePaymentMethodSetupRequest>())).ThrowsAsync(new HttpRequestException("sk_test_secret refused"));

        // Act
        var result = await Provider().BeginSetupAsync(Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEmpty(result.ErrorMessage);
        Assert.DoesNotContain("sk_test_secret", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(result.RedirectUrl);
    }

    [Fact]
    public async Task CompleteSetupAsync_KeepsTheCardStripeKept()
    {
        // Arrange
        SetupAtStripe(Kept());

        // Act
        var result = await Provider().CompleteSetupAsync(Context(setupId: "cs_1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal((StripeConstants.ProcessorKey, "cus_new", "pm_1", "visa", "4242"), (result.PaymentMethod.ProviderKey, result.PaymentMethod.CustomerReference, result.PaymentMethod.PaymentMethodReference, result.PaymentMethod.Brand, result.PaymentMethod.Last4));
    }

    [Theory]
    [InlineData(true, GatewayMode.Live)]
    [InlineData(false, GatewayMode.Testing)]
    public async Task CompleteSetupAsync_KeepsTheModeStripeKeptTheCardIn(bool isLive, GatewayMode expected)
    {
        // Arrange
        SetupAtStripe(Kept(isLive));

        // Act
        var result = await Provider().CompleteSetupAsync(Context(setupId: "cs_1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, result.PaymentMethod.GatewayMode);
    }

    [Theory]
    [InlineData("owner_id", "account-2")]
    [InlineData("owner_kind", "User")]
    [InlineData("user_id", "user-2")]
    [InlineData("owner_id", null)]
    public async Task CompleteSetupAsync_ASetupBegunForSomeoneElse_KeepsNothing(string key, string value)
    {
        // Arrange
        var setup = Kept();

        if (value is null)
        {
            setup.Metadata.Remove(key);
        }
        else
        {
            setup.Metadata[key] = value;
        }

        SetupAtStripe(setup);

        // Act
        var result = await Provider().CompleteSetupAsync(Context(setupId: "cs_1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(result.PaymentMethod);
    }

    [Fact]
    public async Task CompleteSetupAsync_AnUnfinishedMissingOrUnnamedSetup_KeepsNothing()
    {
        // Arrange
        var unfinished = Kept();
        unfinished.IsComplete = false;
        SetupAtStripe(unfinished);

        // Act and assert
        Assert.False((await Provider().CompleteSetupAsync(Context(setupId: "cs_1"), TestContext.Current.CancellationToken)).Succeeded);
        Assert.False((await Provider().CompleteSetupAsync(Context(setupId: "cs_unknown"), TestContext.Current.CancellationToken)).Succeeded);
        Assert.False((await Provider().CompleteSetupAsync(Context(), TestContext.Current.CancellationToken)).Succeeded);
    }

    private void SetupAtStripe(PaymentMethodSetupDetails setup)
        => _setups.Setup(service => service.RetrieveAsync("cs_1")).ReturnsAsync(setup);

    private static PaymentMethodSetupDetails Kept(bool isLive = false)
        => new()
        {
            Id = "cs_1",
            IsComplete = true,
            LiveMode = isLive,
            CustomerId = "cus_new",
            PaymentMethodId = "pm_1",
            Metadata = new Dictionary<string, string> { ["owner_kind"] = PartyKinds.Account, ["owner_id"] = "account-1", ["user_id"] = "user-1" },
        };

    private static PaymentMethodSetupContext Context(PartyRef? owner = null, string setupId = null)
        => new()
        {
            Owner = owner ?? _account,
            OwnerName = "Fabrikam",
            OwnerEmail = "ap@fabrikam.test",
            UserId = "user-1",
            ReturnUrl = ReturnUrl,
            CancelUrl = "https://shop.test/account/billing/Account/account-1/payment-methods",
            ProviderData = setupId is null ? new Dictionary<string, string>() : new Dictionary<string, string> { [StripePaymentMethodSetupProvider.SetupIdDataKey] = setupId },
        };

    private StripePaymentMethodSetupProvider Provider(string apiKey = "sk_test", bool isLive = false)
    {
        var methods = new Mock<IStripePaymentMethodService>();
        methods
            .Setup(service => service.GetInformationAsync("pm_1"))
            .ReturnsAsync(new StripePaymentMethodInfoResponse { Card = new StripePaymentCardInfoResponse { Brand = "visa", LastFour = "4242", ExpirationMonth = 12, ExpirationYear = 2034 } });

        var options = new Mock<IOptionsMonitor<StripeOptions>>();
        options.Setup(monitor => monitor.CurrentValue).Returns(new StripeOptions { ApiKey = apiKey, IsLive = isLive });

        return new StripePaymentMethodSetupProvider(
            _setups.Object,
            methods.Object,
            _customers.Object,
            _wallet.Object,
            _store.Object,
            _partyCustomers.Object,
            options.Object,
            NullLogger<StripePaymentMethodSetupProvider>.Instance,
            new PassThroughStringLocalizer<StripePaymentMethodSetupProvider>());
    }
}
