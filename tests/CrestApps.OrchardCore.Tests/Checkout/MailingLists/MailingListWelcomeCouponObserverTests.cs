using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Checkout.MailingLists;
using CrestApps.OrchardCore.Checkout.MailingLists.Models;
using CrestApps.OrchardCore.Checkout.MailingLists.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Checkout.MailingLists;

/// <summary>
/// The welcome coupon of the Checkout bridge reaches the person only through the neutral seams of mailing lists: the
/// context's incentive for the page and the e-mails, or the member's incentive record with a provider push.
/// </summary>
public sealed class MailingListWelcomeCouponObserverTests
{
    private const string ListId = "list-1";
    private const string MemberId = "member-1";
    private const string Email = "ada@example.com";

    private static readonly DateTime _expires = new(2027, 1, 31, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SignedUpAsync_ACouponAtSignup_IssuesUnderTheIdempotencyKey_AndAddsTheOffer()
    {
        // Arrange
        var harness = new Harness();
        var context = Harness.Context(MailingListCouponTiming.AtSignup, MailingListCouponDelivery.Email);

        // Act
        await harness.Observer.SignedUpAsync(context);

        // Assert
        var request = Assert.Single(harness.Requests);
        Assert.Equal("coupon-1", request.CouponId);
        Assert.Equal("WELCOME-", request.Prefix);
        Assert.Equal("Ada@Example.com", request.CustomerEmail);
        Assert.Equal(TimeSpan.FromDays(30), request.ValidFor);
        Assert.Equal(WelcomeCouponKeys.Build(harness.Hasher, ListId, Email), request.IdempotencyKey);
        Assert.Equal(new RecordRef(MailingListsConstants.MemberRecordKind, MemberId), request.Source);

        var block = Assert.Single(context.Additions.Blocks);
        Assert.Equal("WELCOME-ABC123", block.Highlight);
        Assert.Equal("https://shop.example.com/discount/WELCOME-ABC123", block.LinkUrl);
        Assert.Equal("15% off", block.Text);
        Assert.Equal(_expires, block.UntilUtc);
        Assert.Equal("WELCOME-ABC123", context.Additions.Values[CheckoutMailingListsConstants.ProfileFields.WelcomeCode]);
        Assert.Equal("https://shop.example.com/discount/WELCOME-ABC123", context.Additions.Values[CheckoutMailingListsConstants.WelcomeCodeUrlValue]);
        Assert.False(context.RequestsProviderPush);

        Assert.Equal("WELCOME-ABC123", context.Member.Fields[CheckoutMailingListsConstants.ProfileFields.WelcomeCode]);
        Assert.False(string.IsNullOrEmpty(context.Member.Fields[CheckoutMailingListsConstants.ProfileFields.WelcomeCodeExpires]));
        Assert.True(context.Member.TryGet<MailingListMemberWelcomeCoupon>(out var issued));
        Assert.Equal("code-1", issued.CodeId);
    }

    [Fact]
    public async Task SignedUpAndVerifiedAsync_ASilentSignup_IssueNothing()
    {
        // Arrange
        var harness = new Harness();
        var signedUp = Harness.Context(MailingListCouponTiming.AtSignup, MailingListCouponDelivery.Email, silent: true);
        var verified = Harness.Context(MailingListCouponTiming.AfterVerification, MailingListCouponDelivery.Email, silent: true);

        // Act
        await harness.Observer.SignedUpAsync(signedUp);
        await harness.Observer.VerifiedAsync(verified);

        // Assert
        Assert.Empty(harness.Requests);
        Assert.True(signedUp.Additions.IsEmpty);
        Assert.True(verified.Additions.IsEmpty);
        Assert.False(signedUp.RequestsVerification);
        Assert.Empty(signedUp.Member.Fields);
    }

    [Fact]
    public async Task VerifiedAsync_AProviderThatMapsProfileFields_GetsTheCode_AndSendsItItself()
    {
        // Arrange
        var harness = new Harness(MailingListProviderCapabilities.MapsProfileFields);
        var context = Harness.Context(MailingListCouponTiming.AfterVerification, MailingListCouponDelivery.Provider);

        // Act
        await harness.Observer.VerifiedAsync(context);

        // Assert
        Assert.Single(harness.Requests);
        Assert.True(context.Additions.IsEmpty);
        Assert.True(context.RequestsProviderPush);
        Assert.Equal("WELCOME-ABC123", context.Member.Fields[CheckoutMailingListsConstants.ProfileFields.WelcomeCode]);
    }

    [Fact]
    public async Task VerifiedAsync_AProviderThatCannotHoldTheCode_FallsBackToTheSitesEmail()
    {
        // Arrange
        var harness = new Harness(MailingListProviderCapabilities.None);
        var context = Harness.Context(MailingListCouponTiming.AfterVerification, MailingListCouponDelivery.Provider);

        // Act
        await harness.Observer.VerifiedAsync(context);

        // Assert
        Assert.Single(context.Additions.Blocks);
        Assert.False(context.RequestsProviderPush);
        Assert.Equal("WELCOME-ABC123", context.Member.Fields[CheckoutMailingListsConstants.ProfileFields.WelcomeCode]);
    }

    [Fact]
    public async Task VerifiedAsync_AProviderThatDoesNotKeepTheCodeForThisList_FallsBackToTheSitesEmail()
    {
        // Arrange: Mailchimp takes profile fields, but this list maps no merge field to the code.
        var harness = new Harness(MailingListProviderCapabilities.MapsProfileFields, mapsTheCode: false);
        var context = Harness.Context(MailingListCouponTiming.AfterVerification, MailingListCouponDelivery.Provider);

        // Act
        await harness.Observer.VerifiedAsync(context);

        // Assert: the code is e-mailed by the site rather than lost.
        Assert.Single(context.Additions.Blocks);
        Assert.Equal("WELCOME-ABC123", context.Additions.Values[CheckoutMailingListsConstants.ProfileFields.WelcomeCode]);
    }

    [Fact]
    public async Task VerifiedAsync_AListDeployedFromAnotherSite_IssuesFromTheCouponWithItsCode()
    {
        // Arrange: the coupon's id is the other site's; its code is the same here.
        var harness = new Harness();
        var context = Harness.Context(MailingListCouponTiming.AfterVerification, MailingListCouponDelivery.Email, couponId: "id-on-the-other-site", couponCode: "WELCOME");

        // Act
        await harness.Observer.VerifiedAsync(context);

        // Assert
        Assert.Equal("coupon-1", Assert.Single(harness.Requests).CouponId);
    }

    [Fact]
    public async Task SignedUpAsync_ACodeIssuedBeforeToAnotherMember_IsNeverGivenAgain()
    {
        // Arrange
        var harness = new Harness(alreadyIssued: true);
        var context = Harness.Context(MailingListCouponTiming.AtSignup, MailingListCouponDelivery.Email);

        // Act
        await harness.Observer.SignedUpAsync(context);

        // Assert
        Assert.Single(harness.Requests);
        Assert.True(context.Additions.IsEmpty);
        Assert.Empty(context.Member.Fields);
    }

    private sealed class Harness
    {
        public Harness(MailingListProviderCapabilities capabilities = MailingListProviderCapabilities.None, bool alreadyIssued = false, bool? mapsTheCode = null)
        {
            var issuer = new Mock<ICouponIssuer>();
            issuer.Setup(service => service.IssueAsync(It.IsAny<CouponIssueRequest>(), It.IsAny<CancellationToken>()))
                .Callback<CouponIssueRequest, CancellationToken>((request, _) => Requests.Add(request))
                .ReturnsAsync(CouponIssueResult.Success(
                    new Coupon { ItemId = "coupon-1", Code = "WELCOME", Kind = CouponKind.Percentage, Percentage = 15 },
                    new CouponCode { ItemId = "code-1", CouponId = "coupon-1", Code = "WELCOME-ABC123", ExpiresUtc = _expires },
                    alreadyIssued));

            var provider = new Mock<IMailingListProvider>();
            provider.Setup(value => value.Capabilities).Returns(capabilities);

            if (mapsTheCode is { } maps)
            {
                provider.As<IMailingListProfileFieldMapping>().Setup(mapping => mapping.Maps(It.IsAny<MailingList>(), CheckoutMailingListsConstants.ProfileFields.WelcomeCode)).Returns(maps);
            }

            var providers = new Mock<IMailingListProviderResolver>();
            providers.Setup(resolver => resolver.Resolve(It.IsAny<MailingList>())).Returns(provider.Object);

            var site = new Mock<ISite>();
            site.Setup(value => value.BaseUrl).Returns("https://shop.example.com/");

            var siteService = new Mock<ISiteService>();
            siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

            var coupons = new Mock<ICouponStore>();
            coupons.Setup(store => store.FindByIdAsync("coupon-1", It.IsAny<CancellationToken>())).ReturnsAsync(new Coupon { ItemId = "coupon-1", Code = "WELCOME" });
            coupons.Setup(store => store.GetByCodeAsync("WELCOME", It.IsAny<CancellationToken>())).ReturnsAsync(new Coupon { ItemId = "coupon-1", Code = "WELCOME" });

            Observer = new MailingListWelcomeCouponObserver(
                issuer.Object,
                coupons.Object,
                Hasher,
                providers.Object,
                siteService.Object,
                Mock.Of<ILocalClock>(clock => clock.ConvertToLocalAsync(It.IsAny<DateTimeOffset>()) == Task.FromResult(new DateTimeOffset(_expires))),
                NullLogger<MailingListWelcomeCouponObserver>.Instance,
                new PassThroughStringLocalizer<MailingListWelcomeCouponObserver>());
        }

        public WelcomeCouponKeysTests.FakeKeyedHasher Hasher { get; } = new(1);

        public List<CouponIssueRequest> Requests { get; } = [];

        public MailingListWelcomeCouponObserver Observer { get; }

        public static MailingListMemberContext Context(MailingListCouponTiming timing, MailingListCouponDelivery delivery, bool silent = false, string couponId = "coupon-1", string couponCode = null)
        {
            var list = new MailingList
            {
                ItemId = ListId,
                DisplayText = "News",
                Confirmation = MailingListConfirmation.Email,
            };

            list.Put(new MailingListWelcomeCoupon
            {
                IsEnabled = true,
                CouponId = couponId,
                CouponCode = couponCode,
                Timing = timing,
                Delivery = delivery,
            });

            var member = new MailingListMember
            {
                ItemId = MemberId,
                ListId = ListId,
                NormalizedEmail = Email,
                Contact = new ContactInfo { Email = "Ada@Example.com", Name = "Ada" },
                Status = MailingListMemberStatus.Pending,
            };

            return new MailingListMemberContext
            {
                Member = member,
                List = list,
                Source = MailingListMemberSources.Widget,
                Silent = silent,
            };
        }
    }

    private sealed class PassThroughStringLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
