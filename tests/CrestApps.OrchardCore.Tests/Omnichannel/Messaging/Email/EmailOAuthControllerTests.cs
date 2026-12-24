using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Controllers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.Tests.DataConnectors;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Net.Http.Headers;
using Moq;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

/// <summary>
/// The OAuth sign-in of an address is only completed by the person who started it, in the same browser, within ten
/// minutes.
/// </summary>
public sealed class EmailOAuthControllerTests
{
    private const string AddressId = "address-support";

    private readonly FixedClock _clock = new();
    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly Mock<IEmailOAuthTokenService> _tokens = new();
    private string _state;

    public EmailOAuthControllerTests()
    {
        _tokens
            .Setup(service => service.CreateAuthorizationUrlAsync(It.IsAny<EmailOAuthConnection>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailOAuthConnection _, string _, string state, string _, CancellationToken _) =>
            {
                _state = state;

                return "https://login.example.com/authorize";
            });
        _tokens
            .Setup(service => service.RedeemCodeAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EmailOAuthSignInResult(true, "support@contoso.com", null));
    }

    [Fact]
    public async Task Callback_OfThePersonWhoStarted_RedeemsTheCode()
    {
        var cookie = await StartAsync("ann");
        _clock.UtcNow = _clock.UtcNow.AddMinutes(9);

        await CallbackAsync("ann", cookie, _state);

        AssertRedeemed(Times.Once());
    }

    [Fact]
    public async Task Callback_OfAnotherPerson_IsRefused()
    {
        var cookie = await StartAsync("ann");

        await CallbackAsync("ben", cookie, _state);

        AssertRedeemed(Times.Never());
    }

    [Fact]
    public async Task Callback_AfterTenMinutes_IsRefused()
    {
        var cookie = await StartAsync("ann");
        _clock.UtcNow = _clock.UtcNow.AddMinutes(11);

        await CallbackAsync("ann", cookie, _state);

        AssertRedeemed(Times.Never());
    }

    [Theory]
    [InlineData("another-state", null)]
    [InlineData(null, "not-a-token")]
    public async Task Callback_WithAnotherStateOrAForgedCookie_IsRefused(string state, string cookie)
    {
        var started = await StartAsync("ann");

        await CallbackAsync("ann", cookie ?? started, state ?? _state);

        AssertRedeemed(Times.Never());
    }

    private void AssertRedeemed(Times times)
        => _tokens.Verify(service => service.RedeemCodeAsync(It.IsAny<OmnichannelChannelEndpoint>(), "code", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), times);

    private async Task<string> StartAsync(string userName)
    {
        var controller = Controller(userName);

        Assert.IsType<RedirectResult>(await controller.Start(AddressId));

        return SetCookieHeaderValue.ParseList(controller.Response.Headers.SetCookie)
            .Single(cookie => cookie.Name.Value == EmailOAuthController.StateCookieName)
            .Value.Value;
    }

    private Task<IActionResult> CallbackAsync(string userName, string cookie, string state)
    {
        var controller = Controller(userName);
        controller.Request.Headers.Cookie = $"{EmailOAuthController.StateCookieName}={cookie}";

        return controller.Callback("code", state, error: null);
    }

    private EmailOAuthController Controller(string userName)
    {
        var address = new OmnichannelChannelEndpoint { ItemId = AddressId, Value = "support@contoso.com" };
        address.Put(new EmailAddressSettings { OAuth = new EmailOAuthConnection { Provider = EmailOAuthProviders.Microsoft, ConnectionId = "connection-1" } });

        var endpoints = new Mock<IOmnichannelChannelEndpointManager>();
        endpoints.Setup(manager => manager.FindByIdAsync(AddressId, It.IsAny<CancellationToken>())).ReturnsAsync(address);

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var url = new Mock<IUrlHelper>();
        url.Setup(helper => helper.RouteUrl(It.IsAny<UrlRouteContext>())).Returns("https://site.example.com/callback");

        return new EmailOAuthController(
            authorization.Object,
            endpoints.Object,
            _tokens.Object,
            new SignedTokenService(_protection, _clock),
            Mock.Of<INotifier>(),
            NullLogger<EmailOAuthController>.Instance,
            new PassThroughHtmlLocalizer<EmailOAuthController>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, userName)], "Test")) },
            },
            Url = url.Object,
        };
    }
}
