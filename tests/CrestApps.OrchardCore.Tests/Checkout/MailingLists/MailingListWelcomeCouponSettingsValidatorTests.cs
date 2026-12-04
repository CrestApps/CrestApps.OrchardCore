using CrestApps.Core;
using CrestApps.OrchardCore.Checkout.MailingLists.Models;
using CrestApps.OrchardCore.Checkout.MailingLists.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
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

    [Theory]
    [InlineData(MailingListProviderCapabilities.None, true)]
    [InlineData(MailingListProviderCapabilities.MapsProfileFields, false)]
    public async Task ValidateAsync_TheProviderSendsTheCode_OnlyWhenItTakesProfileFields(MailingListProviderCapabilities capabilities, bool fails)
    {
        var errors = await CreateValidator(capabilities).ValidateAsync(ListWith(new MailingListWelcomeCoupon { IsEnabled = true, CouponId = "welcome", Delivery = MailingListCouponDelivery.Provider }), TestContext.Current.CancellationToken);

        Assert.Equal(fails, errors.Any(error => error.MemberNames.Contains(nameof(MailingListWelcomeCoupon.Delivery))));
    }

    [Fact]
    public async Task ValidateAsync_AListDeployedFromAnotherSite_FindsTheCouponByItsCode()
    {
        // Arrange: the coupon's id is the other site's; its code is the same here.
        var settings = new MailingListWelcomeCoupon { IsEnabled = true, CouponId = "id-on-the-other-site", CouponCode = "WELCOME" };

        // Act
        var errors = await CreateValidator().ValidateAsync(ListWith(settings), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ValidateAsync_TheProviderSendsTheCode_OnlyWhenItKeepsTheCodeForThisList(bool mapsTheCode, bool fails)
    {
        // Arrange: a provider that takes profile fields list by list, as Mailchimp maps them to merge fields.
        var validator = CreateValidator(MailingListProviderCapabilities.MapsProfileFields, mapsTheCode);

        // Act
        var errors = await validator.ValidateAsync(ListWith(new MailingListWelcomeCoupon { IsEnabled = true, CouponId = "welcome", Delivery = MailingListCouponDelivery.Provider }), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(fails, errors.Any(error => error.MemberNames.Contains(nameof(MailingListWelcomeCoupon.Delivery))));
    }

    private static MailingList ListWith(MailingListWelcomeCoupon settings)
    {
        var list = new MailingList { ItemId = "list", DisplayText = "News" };
        list.Put(settings);

        return list;
    }

    private static MailingListWelcomeCouponSettingsValidator CreateValidator(MailingListProviderCapabilities capabilities = MailingListProviderCapabilities.None, bool? mapsTheCode = null)
    {
        var coupons = new Mock<ICouponStore>();
        coupons.Setup(store => store.FindByIdAsync("welcome", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Coupon { ItemId = "welcome", Code = "WELCOME" });
        coupons.Setup(store => store.FindByIdAsync("automatic", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Coupon { ItemId = "automatic", Code = "AUTO", Method = CouponMethod.Automatic });
        coupons.Setup(store => store.GetByCodeAsync("WELCOME", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Coupon { ItemId = "welcome", Code = "WELCOME" });

        var provider = new Mock<IMailingListProvider>();
        provider.Setup(value => value.Capabilities).Returns(capabilities);

        if (mapsTheCode is { } maps)
        {
            provider.As<IMailingListProfileFieldMapping>().Setup(mapping => mapping.Maps(It.IsAny<MailingList>(), "WelcomeCode")).Returns(maps);
        }

        var providers = new Mock<IMailingListProviderResolver>();
        providers.Setup(resolver => resolver.Resolve(It.IsAny<MailingList>())).Returns(provider.Object);

        return new MailingListWelcomeCouponSettingsValidator(
            coupons.Object,
            providers.Object,
            new StringLocalizer<MailingListWelcomeCouponSettingsValidator>(new SourceTextLocalizerFactory()));
    }
}
