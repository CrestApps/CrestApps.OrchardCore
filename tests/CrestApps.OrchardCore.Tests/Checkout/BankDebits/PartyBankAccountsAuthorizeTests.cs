using System.Security.Claims;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Checkout.BankDebits.Controllers;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.BankDebits;
using CrestApps.OrchardCore.Tests.Banking;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tests.Checkout.BankDebits;

/// <summary>
/// A payer who allows payments from their bank account signs for that account: its payment method and its last digits are
/// read from what is kept, and nothing about them from the form.
/// </summary>
public sealed class PartyBankAccountsAuthorizeTests
{
    private const string UserId = "pat";
    private const string LoginName = "pat.d";

    private static readonly PartyRef _party = new(PartyKinds.User, UserId);

    private readonly BankingTestContext _banking = new();
    private readonly InMemoryPaymentAuthorizationService _authorizations = new(() => new DateOnly(2026, 11, 13));
    private readonly Mock<ISavedPaymentMethodStore> _methods = new();
    private readonly Mock<IPartyDirectory> _parties = new();

    [Fact]
    public async Task AuthorizePost_FillsReferenceLabelAndDigits_FromTheKeptAccount()
    {
        // Arrange: the digits kept with the payment method are older than the account's.
        var account = await _banking.CreateAsync("123456789", _party, "My own name for it 0000");

        Keep(account, last4: "0000");

        // Act
        var answer = await Controller().AuthorizePost(PartyKinds.User, UserId, account.ItemId, Form());

        // Assert
        var request = Assert.Single(_authorizations.Requests);

        Assert.Equal("/sign/1", Assert.IsType<RedirectResult>(answer).Url);
        Assert.Equal("method-1", request.MethodReference);
        Assert.Equal("Bank account", request.MethodLabel);
        Assert.Equal("6789", request.Last4);
        Assert.Equal(_party, request.Payer);
    }

    [Theory]
    [InlineData("Pat Doe", null, "Pat Doe")]
    [InlineData("Pat Doe", "Sam Roe", "Pat Doe")]
    [InlineData(null, " Pat Doe ", "Pat Doe")]
    [InlineData(LoginName, "Pat Doe", "Pat Doe")]
    [InlineData(LoginName, " ", null)]
    [InlineData(null, null, null)]
    public async Task AuthorizePost_NeverSignsWithTheLoginName(string contactName, string typedName, string expected)
    {
        // Arrange
        var account = await _banking.CreateAsync("123456789", _party);
        var form = Form();

        Keep(account, last4: "6789");
        form.SignerName = typedName;
        _parties
            .Setup(parties => parties.GetContactInfoAsync(_party, It.IsAny<CancellationToken>()))
            .ReturnsAsync(contactName is null ? null : new ContactInfo { Name = contactName, Email = "pat@example.com" });

        // Act
        var controller = Controller();
        var answer = await controller.AuthorizePost(PartyKinds.User, UserId, account.ItemId, form);

        // Assert
        Assert.Equal(expected, _authorizations.Requests.SingleOrDefault()?.SignerName);

        if (expected is null)
        {
            Assert.True(Assert.IsType<AuthorizeBankPaymentsViewModel>(Assert.IsType<ViewResult>(answer).Model).AsksSignerName);
            Assert.True(controller.ModelState.ContainsKey(nameof(AuthorizeBankPaymentsViewModel.SignerName)));
        }
    }

    // The payment method is kept while the account is checked again, so having one no longer says that it is verified.
    [Theory]
    [InlineData(BankAccountStatus.Unverified)]
    [InlineData(BankAccountStatus.VerificationSent)]
    public async Task Authorize_WhileTheAccountIsCheckedAgain_GoesBackToTheList(BankAccountStatus status)
    {
        // Arrange
        var account = await _banking.CreateAsync("123456789", _party);

        Keep(account, last4: "6789");
        account.Status = status;

        // Act
        var form = await Controller().Authorize(PartyKinds.User, UserId, account.ItemId);
        var answer = await Controller().AuthorizePost(PartyKinds.User, UserId, account.ItemId, Form());

        // Assert
        Assert.IsType<RedirectToRouteResult>(form);
        Assert.IsType<RedirectToRouteResult>(answer);
        Assert.Empty(_authorizations.Requests);
    }

    [Fact]
    public async Task AuthorizePost_ForAnotherPartysAccount_FindsNothing()
    {
        // Arrange
        var account = await _banking.CreateAsync("123456789", new PartyRef(PartyKinds.User, "sam"));

        Keep(account, last4: "6789");

        // Act
        var answer = await Controller().AuthorizePost(PartyKinds.User, UserId, account.ItemId, Form());

        // Assert
        Assert.IsType<NotFoundResult>(answer);
        Assert.Empty(_authorizations.Requests);
    }

    private static AuthorizeBankPaymentsViewModel Form()
        => new() { HolderType = BankAccountHolderType.Consumer, AllowsAll = true, MaxAmount = "500.00", SignerName = "Pat Doe" };

    private void Keep(BankAccount account, string last4)
    {
        account.Status = BankAccountStatus.Verified;
        _methods
            .Setup(store => store.ListAsync(_party, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new CustomerPaymentMethod
                {
                    ItemId = "method-1",
                    OwnerKind = _party.Kind,
                    OwnerId = _party.Id,
                    PaymentMethod = new SavedPaymentMethod
                    {
                        ProviderKey = CheckoutBankDebitsConstants.ProviderKey,
                        PaymentMethodReference = account.ItemId,
                        Brand = "Bank account",
                        Last4 = last4,
                    },
                },
            ]);
    }

    private PartyBankAccountsController Controller()
    {
        var access = new PartyPaymentMethodsAccess(new FakeAuthorizationService((permission, _) => permission.Name == CheckoutPermissions.ManageOwnPaymentMethods.Name));
        var methods = new BankPaymentMethods(_methods.Object);
        var services = new ServiceCollection()
            .AddSingleton(methods)
            .AddSingleton(new BankDebitPayments(null, null, access, methods, null))
            .BuildServiceProvider();

        return new PartyBankAccountsController(
            access,
            _banking.Manager,
            _banking.Service,
            null,
            _authorizations,
            null,
            null,
            null,
            _parties.Object,
            null,
            null,
            null,
            Mock.Of<INotifier>(),
            services,
            new EchoHtmlLocalizer<PartyBankAccountsController>(),
            RecipeRoundTrip.Localizer<PartyBankAccountsController>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId), new Claim(ClaimTypes.Name, LoginName)], "test")),
                },
            },
        };
    }
}
