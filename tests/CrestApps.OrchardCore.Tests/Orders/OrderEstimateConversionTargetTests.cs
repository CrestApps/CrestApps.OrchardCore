using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Orders.Estimates;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// What the order conversion target takes (plan M10 F): a section of products only, in whole units, for a customer
/// with an e-mail address. It refuses recurring lines (they become an agreement), lines without a product, and an
/// estimate sent for an order's quote, saying why in words the estimate's page shows.
/// </summary>
public sealed class OrderEstimateConversionTargetTests
{
    [Fact]
    public void AProductSection_CanBeConverted()
    {
        // Arrange
        var (estimate, section) = Quote(Product("router", 2m, 249m));

        // Act
        var target = CreateTarget();

        // Assert
        Assert.True(target.CanConvert(estimate, section));
        Assert.Null(target.ExplainRefusal(estimate, section));
    }

    [Fact]
    public void ASectionWithRecurringLines_IsRefused()
    {
        // Arrange
        var (estimate, section) = Quote(Product("router", 1m, 249m), new DocumentLine { Id = "watch", Kind = DocumentLineKind.Recurring, ProductId = "monitoring", Name = "Monitoring", Quantity = 1m, UnitPrice = 99m });
        var target = CreateTarget();

        // Act
        var canConvert = target.CanConvert(estimate, section);

        // Assert
        Assert.False(canConvert);
        Assert.Contains("recurring lines", target.ExplainRefusal(estimate, section), StringComparison.Ordinal);
    }

    [Fact]
    public void LinesWithoutAProduct_AreRefused_ByName()
    {
        // Arrange
        var (estimate, section) = Quote(Product("router", 1m, 249m), new DocumentLine { Id = "setup", Kind = DocumentLineKind.Service, Name = "Onsite setup", Quantity = 1m, UnitPrice = 300m });
        var target = CreateTarget();

        // Act
        var canConvert = target.CanConvert(estimate, section);

        // Assert
        Assert.False(canConvert);
        Assert.Contains("Onsite setup", target.ExplainRefusal(estimate, section), StringComparison.Ordinal);
    }

    [Fact]
    public void PartUnits_AreRefused()
    {
        // Arrange
        var (estimate, section) = Quote(Product("cable", 2.5m, 4m));
        var target = CreateTarget();

        // Act
        var canConvert = target.CanConvert(estimate, section);

        // Assert
        Assert.False(canConvert);
        Assert.Contains("whole units", target.ExplainRefusal(estimate, section), StringComparison.Ordinal);
    }

    [Fact]
    public void ACustomerWithoutAnEmailAddress_IsRefused()
    {
        // Arrange
        var (estimate, section) = Quote(Product("router", 1m, 249m));
        estimate.BillTo.Contact = new() { Name = "Fabrikam Ltd." };
        var target = CreateTarget();

        // Act
        var canConvert = target.CanConvert(estimate, section);

        // Assert
        Assert.False(canConvert);
        Assert.Contains("e-mail address", target.ExplainRefusal(estimate, section), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEstimateSentForAnOrdersQuote_IsRefused()
    {
        // Arrange: the estimate is the document of an order's quote, so it is that order already.
        var (estimate, section) = Quote(Product("router", 1m, 249m));
        estimate.SourceType = InvoicingConstants.OrderReferenceType;
        estimate.SourceId = "order-1";
        var target = CreateTarget();

        // Act
        var canConvert = target.CanConvert(estimate, section);

        // Assert
        Assert.False(canConvert);
        Assert.Contains("order's quote", target.ExplainRefusal(estimate, section), StringComparison.Ordinal);
    }

    [Fact]
    public void TheAcceptedUnitPrice_IsTheNetLessTheEstimatesDiscountShare()
    {
        // Arrange: two units at 249.00 less 10% (net 448.20), and 20.00 of the estimate's own discount on the line.
        var estimate = new Estimate { Currency = "USD" };
        var line = new DocumentLine { Quantity = 2m, UnitPrice = 249m, DiscountPercent = 10m, Net = 448.20m, DocumentDiscount = 20m, TaxAmount = 42.82m, Total = 471.02m };

        // Act
        var unitPrice = OrderEstimateConversionTarget.AcceptedUnitPrice(estimate, line);
        estimate.PricesIncludeTax = true;
        var withTax = OrderEstimateConversionTarget.AcceptedUnitPrice(estimate, line);

        // Assert
        Assert.Equal(214.10m, unitPrice);
        Assert.Equal(235.51m, withTax);
    }

    [Fact]
    public void AnEstimateNeverCalculated_IsPricedFromItsLines()
    {
        // Arrange
        var estimate = new Estimate { Currency = "USD" };
        var line = new DocumentLine { Quantity = 4m, UnitPrice = 10m, DiscountAmount = 4m };

        // Act
        var unitPrice = OrderEstimateConversionTarget.AcceptedUnitPrice(estimate, line);

        // Assert
        Assert.Equal(9m, unitPrice);
    }

    private static OrderEstimateConversionTarget CreateTarget()
        => new(drafts: null, orders: null, store: null, httpContextAccessor: null, new PassThroughStringLocalizer<OrderEstimateConversionTarget>());

    private static DocumentLine Product(string id, decimal quantity, decimal unitPrice)
        => new() { Id = id, Kind = DocumentLineKind.Item, ProductId = "product-" + id, Name = id, Quantity = quantity, UnitPrice = unitPrice, Net = quantity * unitPrice };

    private static (Estimate Estimate, EstimateSection Section) Quote(params DocumentLine[] lines)
    {
        var estimate = new Estimate
        {
            ItemId = "estimate-1",
            Number = "EST-1001",
            Currency = "USD",
            Status = EstimateStatus.Accepted,
            BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acc-1"), Contact = new() { Name = "Fabrikam Ltd.", Email = "buyer@fabrikam.example" } },
            Lines = [new DocumentLine { Id = "hardware", Kind = DocumentLineKind.Section, Name = "Hardware", Quantity = 0m }, .. lines],
        };

        return (estimate, EstimateSections.Find(estimate, "hardware"));
    }
}
