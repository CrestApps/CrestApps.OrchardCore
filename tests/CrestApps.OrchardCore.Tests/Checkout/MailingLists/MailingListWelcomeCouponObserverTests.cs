using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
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
    public async Task SignedUpAsync_ACouponAtSignup_IssuesUnderTheIdempotencyKey_AndSetsTheIncentive()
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
        Assert.Equal(await WelcomeCouponKeys.BuildAsync(harness.Hasher, ListId, Email, TestContext.Current.CancellationToken), request.IdempotencyKey);
        Assert.Equal(new RecordRef(MailingListsConstants.MemberRecordKind, MemberId), request.Source);

        Assert.NotNull(context.Incentive);
        Assert.Equal("WELCOME-ABC123", context.Incentive.Code);
        Assert.Equal("https://shop.example.com/discount/WELCOME-ABC123", context.Incentive.Url);
        Assert.Equal("15% off", context.Incentive.Description);
        Assert.Equal(_expires, context.Incentive.ExpiresUtc);
        Assert.False(context.RequestsProviderPush);

        Assert.True(context.Member.TryGet<MailingListMemberIncentive>(out var stored));
        Assert.Equal("WELCOME-ABC123", stored.Code);
        Assert.False(stored.ForProvider);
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
        Assert.Null(signedUp.Incentive);
        Assert.Null(verified.Incentive);
        Assert.False(signedUp.RequestsVerification);
        Assert.False(signedUp.Member.TryGet<MailingListMemberIncentive>(out _));
    }

    [Fact]
    public async Task VerifiedAsync_AProviderThatDeliversWelcomeOffers_StoresTheCodeForTheProvider_AndRequestsAPush()
    {
        // Arrange
        var harness = new Harness(MailingListProviderCapabilities.DeliversWelcomeOffer);
        var context = Harness.Context(MailingListCouponTiming.AfterVerification, MailingListCouponDelivery.Provider);

        // Act
        await harness.Observer.VerifiedAsync(context);

        // Assert
        Assert.Single(harness.Requests);
        Assert.Null(context.Incentive);
        Assert.True(context.RequestsProviderPush);
        Assert.True(context.Member.TryGet<MailingListMemberIncentive>(out var stored));
        Assert.Equal("WELCOME-ABC123", stored.Code);
        Assert.Equal(_expires, stored.ExpiresUtc);
        Assert.True(stored.ForProvider);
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
        Assert.NotNull(context.Incentive);
        Assert.False(context.RequestsProviderPush);
        Assert.True(context.Member.TryGet<MailingListMemberIncentive>(out var stored));
        Assert.False(stored.ForProvider);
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
        Assert.Null(context.Incentive);
        Assert.False(context.Member.TryGet<MailingListMemberIncentive>(out _));
    }

    private sealed class Harness
    {
        public Harness(MailingListProviderCapabilities capabilities = MailingListProviderCapabilities.None, bool alreadyIssued = false)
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

            var providers = new Mock<IMailingListProviderResolver>();
            providers.Setup(resolver => resolver.Resolve(It.IsAny<MailingList>())).Returns(provider.Object);

            var site = new Mock<ISite>();
            site.Setup(value => value.BaseUrl).Returns("https://shop.example.com/");

            var siteService = new Mock<ISiteService>();
            siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

            Observer = new MailingListWelcomeCouponObserver(
                issuer.Object,
                Hasher,
                providers.Object,
                siteService.Object,
                NullLogger<MailingListWelcomeCouponObserver>.Instance,
                new PassThroughStringLocalizer<MailingListWelcomeCouponObserver>());
        }

        public WelcomeCouponKeysTests.FakeKeyedHasher Hasher { get; } = new(1);

        public List<CouponIssueRequest> Requests { get; } = [];

        public MailingListWelcomeCouponObserver Observer { get; }

        public static MailingListMemberContext Context(MailingListCouponTiming timing, MailingListCouponDelivery delivery, bool silent = false)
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
                CouponId = "coupon-1",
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
