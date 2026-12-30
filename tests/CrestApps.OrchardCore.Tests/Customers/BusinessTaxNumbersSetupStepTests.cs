using CrestApps.Core.Services;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Moq;

namespace CrestApps.OrchardCore.Tests.Customers;

/// <summary>
/// A business customer is taxed as a consumer until an administrator verifies their tax number, and an upgraded store has
/// none verified. The setup guide says so while a tax rule in use tells businesses from consumers.
/// </summary>
public sealed class BusinessTaxNumbersSetupStepTests
{
    public static TheoryData<bool, bool, bool, bool> Rules => new()
    {
        // The rule is for one kind of customer, uses reverse charge, is enabled; the step warns.
        { true, false, true, true },
        { false, true, true, true },
        { false, false, true, false },
        { true, true, false, false },
    };

    [Theory]
    [MemberData(nameof(Rules))]
    public async Task AnUnverifiedBusiness_IsPointedOut_OnlyWhenARuleTellsBusinessesApart(bool scoped, bool reverseCharge, bool enabled, bool warns)
    {
        var rule = new TaxRule { CustomerType = scoped ? CustomerTaxType.B2C : null, ReverseCharge = reverseCharge, Enabled = enabled };

        var isDone = await IsDoneAsync(rule, new Customer { ItemId = "1", Kind = CustomerKind.Business, TaxId = "DE123" });

        Assert.Equal(!warns, isDone);
    }

    [Fact]
    public async Task VerifiedBusinessesConsumersAndDisabledCustomers_NeedNothing()
    {
        var isDone = await IsDoneAsync(
            new TaxRule { ReverseCharge = true },
            new Customer { ItemId = "1", Kind = CustomerKind.Business, TaxId = "DE123", TaxIdVerified = true },
            new Customer { ItemId = "2", Kind = CustomerKind.Person },
            new Customer { ItemId = "3", Kind = CustomerKind.Business, Status = CustomerStatus.Disabled });

        Assert.True(isDone);
    }

    private static async Task<bool?> IsDoneAsync(TaxRule rule, params Customer[] customers)
    {
        var store = new InMemoryCustomerStore();
        store.Customers.AddRange(customers);
        var rules = new Mock<INamedCatalog<TaxRule>>();
        rules.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([rule]);

        var step = new BusinessTaxNumbersSetupStep(
            store,
            rules.Object,
            Mock.Of<LinkGenerator>(),
            Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext()),
            new PassThroughStringLocalizer<BusinessTaxNumbersSetupStep>());

        return (await step.DescribeAsync(TestContext.Current.CancellationToken)).IsDone;
    }
}
