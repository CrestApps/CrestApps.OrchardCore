using CrestApps.Core;
using CrestApps.OrchardCore.Checkout.MailingLists.Models;
using CrestApps.OrchardCore.Checkout.MailingLists.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.Checkout.MailingLists;

/// <summary>
/// The welcome coupon's rules run through the list's settings validators, so a recipe is checked like the editor.
/// </summary>
public sealed class MailingListWelcomeCouponSettingsValidatorTests
{
    [Fact]
    public async Task ValidateAsync_TurnedOff_ChecksNothing()
    {
        var errors = await CreateValidator().ValidateAsync(ListWith(new MailingListWelcomeCoupon { IsEnabled = false, ValidForDays = 0 }), TestContext.Current.CancellationToken);

        Assert.Empty(errors);
    }

    [Fact]
    public async Task ValidateAsync_AValidCoupon_HasNoErrors()
    {
        var errors = await CreateValidator().ValidateAsync(ListWith(new MailingListWelcomeCoupon { IsEnabled = true, CouponId = "welcome", Prefix = "WELCOME-1", ValidForDays = 30 }), TestContext.Current.CancellationToken);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(null, nameof(MailingListWelcomeCoupon.CouponId))]
    [InlineData("missing", nameof(MailingListWelcomeCoupon.CouponId))]
    [InlineData("automatic", nameof(MailingListWelcomeCoupon.CouponId))]
    public async Task ValidateAsync_WithoutACouponCodesCanComeFrom_Fails(string couponId, string member)
    {
        var errors = await CreateValidator().ValidateAsync(ListWith(new MailingListWelcomeCoupon { IsEnabled = true, CouponId = couponId }), TestContext.Current.CancellationToken);

        Assert.Contains(member, Assert.Single(errors).MemberNames);
    }

    [Theory]
    [InlineData("welcome")]
    [InlineData("TOO-LONG-A-PREFIX-FOR-A-CODE")]
    public async Task ValidateAsync_ABadPrefix_Fails(string prefix)
    {
        var errors = await CreateValidator().ValidateAsync(ListWith(new MailingListWelcomeCoupon { IsEnabled = true, CouponId = "welcome", Prefix = prefix }), TestContext.Current.CancellationToken);

        Assert.Contains(nameof(MailingListWelcomeCoupon.Prefix), Assert.Single(errors).MemberNames);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(MailingListWelcomeCouponSettingsValidator.MaxValidForDays + 1)]
    public async Task ValidateAsync_DaysOutOfRange_Fails(int days)
    {
        var errors = await CreateValidator().ValidateAsync(ListWith(new MailingListWelcomeCoupon { IsEnabled = true, CouponId = "welcome", ValidForDays = days }), TestContext.Current.CancellationToken);

        Assert.Contains(nameof(MailingListWelcomeCoupon.ValidForDays), Assert.Single(errors).MemberNames);
    }

    private static MailingList ListWith(MailingListWelcomeCoupon settings)
    {
        var list = new MailingList { ItemId = "list", DisplayText = "News" };
        list.Put(settings);

        return list;
    }

    private static MailingListWelcomeCouponSettingsValidator CreateValidator()
    {
        var coupons = new Mock<ICouponStore>();
        coupons.Setup(store => store.FindByIdAsync("welcome", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Coupon { ItemId = "welcome", Code = "WELCOME" });
        coupons.Setup(store => store.FindByIdAsync("automatic", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Coupon { ItemId = "automatic", Code = "AUTO", Method = CouponMethod.Automatic });

        return new MailingListWelcomeCouponSettingsValidator(
            coupons.Object,
            new StringLocalizer<MailingListWelcomeCouponSettingsValidator>(new SourceTextLocalizerFactory()));
    }
}
