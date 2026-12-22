using System.Security.Claims;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Subscriptions.Controllers;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// The page staff charge an installment plan from shows the payment method that would be charged now, so nobody confirms
/// one card and charges another, and an expired card that is no longer the default gives no warning.
/// </summary>
public sealed class InstallmentPlanDetailPageTests
{
    private static readonly DateTime _now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(null, "1881", false)]
    [InlineData("card-1", "4242", true)]
    public async Task Detail_ShowsThePaymentMethodChargedNow(string savedPaymentMethodId, string expected, bool expired)
    {
        // Arrange: the plan last read a card that has expired; the account that pays keeps another default since.
        var account = new PartyRef(PartyKinds.Account, "acme");
        var transaction = new Transaction { ItemId = "tx-1", OwnerId = "customer-1" };
        transaction.SetPayer(account);

        var plan = new InstallmentPlan
        {
            ItemId = "plan-1",
            Status = InstallmentPlanStatus.Active,
            CollectionMethod = InstallmentCollectionMethod.AutoCharge,
            SavedPaymentMethodId = savedPaymentMethodId,
            PaymentMethod = new SavedPaymentMethod { Brand = "visa", Last4 = "4242", ExpirationMonth = 1, ExpirationYear = 2026 },
            Payments = [new InstallmentPlanPayment { Number = 1, TransactionId = "tx-1", Status = InstallmentPaymentStatus.Scheduled }],
        };

        var cards = new Mock<ISavedPaymentMethodStore>();
        cards.Setup(store => store.GetDefaultAsync(account, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CustomerPaymentMethod { ItemId = "card-2", Owner = account, PaymentMethod = new SavedPaymentMethod { Brand = "visa", Last4 = "1881", ExpirationMonth = 1, ExpirationYear = 2030 } });

        var plans = new Mock<IInstallmentPlanStore>();
        plans.Setup(store => store.FindByIdAsync("plan-1", It.IsAny<CancellationToken>())).ReturnsAsync(plan);

        var transactions = new Mock<ITransactionManager>();
        transactions.Setup(manager => manager.FindByIdAsync("tx-1", It.IsAny<CancellationToken>())).ReturnsAsync(transaction);

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var features = new Mock<IShellFeaturesManager>();
        features.Setup(manager => manager.GetEnabledFeaturesAsync()).ReturnsAsync([]);

        var services = new ServiceCollection()
            .AddSingleton(cards.Object)
            .AddSingleton(transactions.Object)
            .AddSingleton(features.Object)
            .BuildServiceProvider();

        using var controller = new InstallmentPlansController(
            plans.Object,
            Mock.Of<IInstallmentPlanService>(),
            null,
            null,
            [],
            transactions.Object,
            null,
            authorization.Object,
            null,
            Mock.Of<IClock>(clock => clock.UtcNow == _now),
            null,
            null,
            null,
            new PassThroughStringLocalizer<InstallmentPlansController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } },
            TempData = Mock.Of<ITempDataDictionary>(),
        };

        // Act
        var result = await controller.Detail("plan-1");

        // Assert
        var model = Assert.IsType<InstallmentPlanDetailViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Contains(expected, model.PaymentMethod.Describe(), StringComparison.Ordinal);
        Assert.Equal(expired, model.PaymentMethod.IsExpired(model.UtcNow));
    }
}
