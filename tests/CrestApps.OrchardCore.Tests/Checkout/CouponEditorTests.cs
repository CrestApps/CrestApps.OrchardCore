using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// Pins what the coupon admin moved into <see cref="CouponEditor"/>: the checks of a request to generate codes, in the
/// order the page reports them, and the form the editor opens with for a stored coupon.
/// </summary>
public sealed class CouponEditorTests
{
    /// <summary>
    /// A valid request has no problem: a count from 1 to the most at a time, a prefix of up to 12 letters, digits or
    /// dashes or none, and a limit per code above zero or none.
    /// </summary>
    [Theory]
    [InlineData(1, null, null)]
    [InlineData(CheckoutConstants.MaxGeneratedCodes, "SPRING-26", 1)]
    [InlineData(10, "ABCDEFGHIJKL", 5)]
    [InlineData(10, "", null)]
    public void CheckCodeGeneration_ValidRequest_HasNoProblem(int count, string prefix, int? usesPerCode)
    {
        // Arrange
        var coupon = new Coupon { Method = CouponMethod.Code };

        // Act
        var problem = CouponEditor.CheckCodeGeneration(coupon, count, prefix, usesPerCode);

        // Assert
        Assert.Equal(CouponCodeGenerationProblem.None, problem);
    }

    /// <summary>
    /// Each bad part of a request is reported as its own problem.
    /// </summary>
    [Theory]
    [InlineData(0, null, null, CouponCodeGenerationProblem.Count)]
    [InlineData(CheckoutConstants.MaxGeneratedCodes + 1, null, null, CouponCodeGenerationProblem.Count)]
    [InlineData(10, "ABCDEFGHIJKLM", null, CouponCodeGenerationProblem.Prefix)]
    [InlineData(10, "SPRING_26", null, CouponCodeGenerationProblem.Prefix)]
    [InlineData(10, "SALE!", null, CouponCodeGenerationProblem.Prefix)]
    [InlineData(10, null, 0, CouponCodeGenerationProblem.UsesPerCode)]
    [InlineData(10, null, -3, CouponCodeGenerationProblem.UsesPerCode)]
    public void CheckCodeGeneration_BadRequest_ReportsTheProblem(int count, string prefix, int? usesPerCode, CouponCodeGenerationProblem expected)
    {
        // Arrange
        var coupon = new Coupon { Method = CouponMethod.Code };

        // Act
        var problem = CouponEditor.CheckCodeGeneration(coupon, count, prefix, usesPerCode);

        // Assert
        Assert.Equal(expected, problem);
    }

    /// <summary>
    /// The first problem wins, in the page's order: an automatic discount, then the count, then the prefix, then the
    /// limit per code.
    /// </summary>
    [Fact]
    public void CheckCodeGeneration_SeveralProblems_ReportsTheFirstInOrder()
    {
        // Arrange
        var automatic = new Coupon { Method = CouponMethod.Automatic };
        var code = new Coupon { Method = CouponMethod.Code };

        // Act
        var forAutomatic = CouponEditor.CheckCodeGeneration(automatic, 0, "BAD PREFIX", 0);
        var countFirst = CouponEditor.CheckCodeGeneration(code, 0, "BAD PREFIX", 0);
        var prefixNext = CouponEditor.CheckCodeGeneration(code, 5, "BAD PREFIX", 0);

        // Assert
        Assert.Equal(CouponCodeGenerationProblem.Automatic, forAutomatic);
        Assert.Equal(CouponCodeGenerationProblem.Count, countFirst);
        Assert.Equal(CouponCodeGenerationProblem.Prefix, prefixNext);
    }

    /// <summary>
    /// The editor opens with the coupon's values; quantities of zero for a buy-X-get-Y offer show as blank, and the lists
    /// show as comma-separated text.
    /// </summary>
    [Fact]
    public void ToModel_FillsTheFormFromTheCoupon()
    {
        // Arrange
        var starts = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var coupon = new Coupon
        {
            ItemId = "coupon-1",
            Code = "SPRING",
            Method = CouponMethod.Code,
            OnlyGeneratedCodes = true,
            Description = "Spring sale",
            Kind = CouponKind.Percentage,
            Percentage = 15m,
            Amount = 5m,
            Currency = "USD",
            IsEnabled = false,
            StartsUtc = starts,
            MaxRedemptions = 100,
            MinimumAmount = 20m,
            MaximumAmount = 500m,
            MaxRedemptionsPerCustomer = 1,
            MinimumQuantity = 2,
            BuyQuantity = 0,
            GetQuantity = 0,
            MaxApplicationsPerOrder = 3,
            CombinesWithProductDiscounts = true,
            CombinesWithShippingDiscounts = true,
            RedemptionCount = 12,
            Sources = ["Storefront", "PointOfSale"],
            ReferenceTypes = ["Order"],
            CustomerId = "customer-1",
            CustomerEmail = "ada@example.com",
        };

        // Act
        var model = CouponEditor.ToModel(coupon);

        // Assert
        Assert.Equal(("coupon-1", "SPRING", CouponMethod.Code, true), (model.ItemId, model.Code, model.Method, model.OnlyGeneratedCodes));
        Assert.Equal(("Spring sale", CouponKind.Percentage, 15m, 5m, "USD"), (model.Description, model.Kind, model.Percentage, model.Amount, model.Currency));
        Assert.False(model.IsEnabled);
        Assert.Equal(starts, model.StartsUtc);
        Assert.Null(model.EndsUtc);
        Assert.Equal(100, model.MaxRedemptions);
        Assert.Equal((20m, 500m), (model.MinimumAmount, model.MaximumAmount));
        Assert.Equal((1, 2), (model.MaxRedemptionsPerCustomer, model.MinimumQuantity));
        Assert.Null(model.BuyQuantity);
        Assert.Null(model.GetQuantity);
        Assert.Equal(3, model.MaxApplicationsPerOrder);
        Assert.Equal((true, false, true), (model.CombinesWithProductDiscounts, model.CombinesWithOrderDiscounts, model.CombinesWithShippingDiscounts));
        Assert.Equal(12, model.RedemptionCount);
        Assert.Equal("Storefront, PointOfSale", model.Sources);
        Assert.Equal("Order", model.ReferenceTypes);
        Assert.Equal(("customer-1", "ada@example.com"), (model.CustomerId, model.CustomerEmail));
    }

    /// <summary>
    /// A buy-X-get-Y offer shows its quantities, and empty lists show as empty text.
    /// </summary>
    [Fact]
    public void ToModel_BuyXGetY_ShowsItsQuantities()
    {
        // Arrange
        var coupon = new Coupon { Kind = CouponKind.BuyXGetY, BuyQuantity = 2, GetQuantity = 1, Sources = null, ReferenceTypes = [] };

        // Act
        var model = CouponEditor.ToModel(coupon);

        // Assert
        Assert.Equal(2, model.BuyQuantity);
        Assert.Equal(1, model.GetQuantity);
        Assert.Equal(string.Empty, model.Sources);
        Assert.Equal(string.Empty, model.ReferenceTypes);
    }
}
