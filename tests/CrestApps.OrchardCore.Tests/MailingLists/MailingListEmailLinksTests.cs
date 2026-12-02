using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core.Emails;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// The links of mailing list e-mails are built on the site's base URL only: the request's host is whatever the client
/// sent, and a sign-up is anonymous. Without a base URL no mailing list e-mail goes out, as campaigns don't.
/// </summary>
public sealed class MailingListEmailLinksTests
{
    private const string ForgedHost = "evil.example";

    private readonly Mock<ITemplatedEmailOutbox> _outbox = new();
    private readonly List<TemplatedEmailContent> _sent = [];

    public MailingListEmailLinksTests()
    {
        _outbox
            .Setup(outbox => outbox.SendAsync(It.IsAny<TemplatedEmail>(), It.IsAny<Func<CancellationToken, Task<TemplatedEmailContent>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (TemplatedEmail _, Func<CancellationToken, Task<TemplatedEmailContent>> build, CancellationToken cancellationToken) =>
            {
                _sent.Add(await build(cancellationToken));

                return new TemplatedEmailOutboxResult { Status = TemplatedEmailOutboxStatus.Sent };
            });
    }

    [Fact]
    public async Task TheConfirmationLink_IsBuiltOnTheBaseUrl_NeverOnTheRequestsHost()
    {
        // Arrange
        var emails = Emails(baseUrl: "https://shop.example.com/");

        // Act
        var sent = await emails.SendConfirmAsync(List(), Member(), incentive: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(sent);

        var content = Assert.Single(_sent);

        Assert.Contains("https://shop.example.com/mailing-lists/verify?token=", content.Html);
        Assert.DoesNotContain(ForgedHost, content.Html);
    }

    [Fact]
    public async Task WithoutABaseUrl_NoConfirmationIsSent_EvenThoughARequestCouldGiveAHost()
    {
        // Arrange
        var emails = Emails(baseUrl: null);

        // Act
        var sent = await emails.SendConfirmAsync(List(), Member(), incentive: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(sent);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task WithoutABaseUrl_NoWelcomeIsSent_SinceItCouldCarryNoUnsubscribeLink()
    {
        // Arrange
        var emails = Emails(baseUrl: null);

        // Act
        var sent = await emails.SendWelcomeAsync(List(), Member(), incentive: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(sent);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task TheWelcomeE_mail_CarriesItsUnsubscribeLink_OnTheBaseUrl()
    {
        // Arrange
        var emails = Emails(baseUrl: "https://shop.example.com");

        // Act
        var sent = await emails.SendWelcomeAsync(List(), Member(), incentive: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(sent);
        Assert.Contains("https://shop.example.com/email-preferences?token=", Assert.Single(_sent).Html);
    }

    private MailingListEmails Emails(string baseUrl)
    {
        var site = new Mock<ISite>();
        site.SetupGet(value => value.BaseUrl).Returns(baseUrl);
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        // A request that came in with a forged host, as an anonymous sign-up can.
        var request = new DefaultHttpContext();
        request.Request.Scheme = "https";
        request.Request.Host = new HostString(ForgedHost);

        var clock = new MailingListTestClock();
        var tokens = SignedLinkDoubles.Tokens(clock: clock);
        var urls = SignedLinkDoubles.Urls(siteService.Object, TemplateLinkGenerator.ForToken(MailingListsConstants.RouteNames.Verify, "/mailing-lists/verify?token="), request);

        return new MailingListEmails(
            _outbox.Object,
            Mock.Of<ITemplatedEmailOutboxStore>(),
            new UnsubscribeLinks(tokens, siteService.Object),
            urls,
            tokens,
            Mock.Of<ILocalClock>(),
            clock,
            NullLogger<MailingListEmails>.Instance,
            new PassThroughStringLocalizer<MailingListEmails>());
    }

    private static MailingList List()
        => new() { ItemId = "list-1", DisplayText = "Weekly News" };

    private static MailingListMember Member()
        => new()
        {
            ItemId = "member-1",
            ListId = "list-1",
            NormalizedEmail = "ada@example.com",
            Contact = new ContactInfo { Email = "ada@example.com", Name = "Ada" },
            VerificationNonce = "0123456789ABCDEF0123456789ABCDEF",
            Status = MailingListMemberStatus.Pending,
        };
}
