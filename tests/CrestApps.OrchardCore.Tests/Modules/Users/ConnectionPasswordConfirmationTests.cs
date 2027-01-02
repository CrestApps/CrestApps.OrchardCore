using System.Security.Claims;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// A password confirmed for a chat or a connected application holds for that connection and that person only, and a link
/// works only for the person it was made for.
/// </summary>
public sealed class ConnectionPasswordConfirmationTests
{
    private const string SignInCookie = "orchauth_default";

    private static readonly ClaimsPrincipal _lee = User("lee-id");

    private readonly MemoryDistributedCache _cache = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly Mock<IClock> _clock = new();
    private DateTime _now = new(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc);
    private string _link;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionPasswordConfirmationTests"/> class.
    /// </summary>
    public ConnectionPasswordConfirmationTests()
    {
        _clock.SetupGet(clock => clock.UtcNow).Returns(() => _now);
    }

    [Fact]
    public async Task AConfirmedBrowser_IsConfirmedForThatSignInOnly()
    {
        // Arrange
        var token = Link(Browser("first"), _lee);

        // Act: the page the link opens confirms it.
        var before = await IsConfirmedAsync(Browser("first"), _lee);
        var confirmed = await Service(Browser("first")).ConfirmAsync(_lee, token, TestContext.Current.CancellationToken);
        var after = await IsConfirmedAsync(Browser("first"), _lee);
        var anotherSignIn = await IsConfirmedAsync(Browser("second"), _lee);
        var anotherSite = await IsConfirmedAsync(Browser("first"), _lee, tenant: "Other");

        // Assert
        Assert.False(before);
        Assert.True(confirmed);
        Assert.True(after);
        Assert.False(anotherSignIn);
        Assert.False(anotherSite);
    }

    [Fact]
    public async Task AnApplication_IsConfirmedAcrossItsTokens_AndNoOtherApplicationIs()
    {
        // Arrange: the application renews its access token under the same authorization.
        var user = User("lee-id", ("oi_au_id", "authorization-1"), ("client_id", "desk-app"));
        var other = User("lee-id", ("oi_au_id", "authorization-2"), ("client_id", "other-app"));
        var token = Link(Application("one"), user);

        // Act: the person confirms in the browser they are signed in to.
        var request = Service(Browser("first")).Read(_lee, token);

        await Service(Browser("first")).ConfirmAsync(_lee, token, TestContext.Current.CancellationToken);

        var renewed = await IsConfirmedAsync(Application("two"), user);
        var otherApplication = await IsConfirmedAsync(Application("three"), other);
        var browser = await IsConfirmedAsync(Browser("first"), _lee);

        // Assert
        Assert.Equal((false, "desk-app"), (request.IsBrowser, request.Client));
        Assert.True(renewed);
        Assert.False(otherApplication);
        Assert.False(browser);
    }

    [Fact]
    public async Task ALinkMadeForSomeoneElse_ConfirmsNothing()
    {
        // Arrange
        var sam = User("sam-id");
        var token = Link(Browser("first"), _lee);

        // Act
        var read = Service(Browser("second")).Read(sam, token);
        var bySam = await Service(Browser("second")).ConfirmAsync(sam, token, TestContext.Current.CancellationToken);
        var changed = await Service(Browser("first")).ConfirmAsync(_lee, token + "x", TestContext.Current.CancellationToken);
        var confirmed = await IsConfirmedAsync(Browser("first"), _lee);

        // Assert
        Assert.Null(read);
        Assert.False(bySam);
        Assert.False(changed);
        Assert.False(confirmed);
    }

    [Fact]
    public void ALink_ExpiresWithTheWindow()
    {
        // Arrange
        var token = Link(Browser("first"), _lee);

        // Act
        _now = _now.AddMinutes(9);

        var inTime = Service(Browser("first")).Read(_lee, token);

        _now = _now.AddMinutes(2);

        var late = Service(Browser("first")).Read(_lee, token);

        // Assert
        Assert.NotNull(inTime);
        Assert.Null(late);
    }

    [Fact]
    public async Task APasswordConfirmedOnAPage_CountsInTheChatOfThatBrowser_NotForAnApplicationThatSendsItsCookies()
    {
        // Arrange
        var application = Application("one");

        application.Request.Headers.Cookie = Browser("first").Request.Headers.Cookie;

        // Act
        var chat = await Service(Browser("first"), pageConfirmed: true).IsConfirmedAsync(_lee, TestContext.Current.CancellationToken);
        var withToken = await Service(application, pageConfirmed: true).IsConfirmedAsync(_lee, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(chat);
        Assert.False(withToken);
    }

    [Fact]
    public async Task SomeoneWhoIsNotSignedIn_OrHasNoConnection_GetsNoLink()
    {
        // Arrange
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        // Act and assert
        Assert.Null(Service(Browser("first")).GetConfirmationUrl(anonymous));
        Assert.Null(Service(new DefaultHttpContext()).GetConfirmationUrl(_lee));
        Assert.Null(Service(null).GetConfirmationUrl(_lee));
        Assert.False(await IsConfirmedAsync(Browser("first"), anonymous));
    }

    // The token of the link the service gives.
    private string Link(HttpContext httpContext, ClaimsPrincipal user)
    {
        Assert.Equal("https://site.test/confirm", Service(httpContext).GetConfirmationUrl(user));

        return _link;
    }

    private Task<bool> IsConfirmedAsync(HttpContext httpContext, ClaimsPrincipal user, string tenant = ShellSettings.DefaultShellName)
        => Service(httpContext, tenant: tenant).IsConfirmedAsync(user, TestContext.Current.CancellationToken);

    private ConnectionPasswordConfirmation Service(HttpContext httpContext, bool pageConfirmed = false, string tenant = ShellSettings.DefaultShellName)
    {
        var links = new Mock<LinkGenerator>();

        links
            .Setup(generator => generator.GetUriByAddress(It.IsAny<HttpContext>(), It.IsAny<RouteValuesAddress>(), It.IsAny<RouteValueDictionary>(), It.IsAny<RouteValueDictionary>(), It.IsAny<string>(), It.IsAny<HostString?>(), It.IsAny<PathString?>(), It.IsAny<FragmentString>(), It.IsAny<LinkOptions>()))
            .Returns((HttpContext _, RouteValuesAddress _, RouteValueDictionary values, RouteValueDictionary _, string _, HostString? _, PathString? _, FragmentString _, LinkOptions _) =>
            {
                _link = (string)values["connection"];

                return "https://site.test/confirm";
            });

        var page = new Mock<IPasswordConfirmation>();

        page.SetupGet(confirmation => confirmation.Window).Returns(TimeSpan.FromMinutes(10));
        page.Setup(confirmation => confirmation.IsConfirmedAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(pageConfirmed);

        var cookies = new CookieAuthenticationOptions();

        cookies.Cookie.Name = SignInCookie;

        return new ConnectionPasswordConfirmation(
            page.Object,
            new HttpContextAccessor { HttpContext = httpContext },
            new SignedTokenService(_protection, _clock.Object),
            _cache,
            Mock.Of<IOptionsMonitor<CookieAuthenticationOptions>>(monitor => monitor.Get(IdentityConstants.ApplicationScheme) == cookies),
            links.Object,
            new ShellSettings { Name = tenant });
    }

    private static DefaultHttpContext Browser(string signIn)
    {
        var httpContext = new DefaultHttpContext();

        httpContext.Request.Headers.Cookie = $"{SignInCookie}={signIn}";

        return httpContext;
    }

    private static DefaultHttpContext Application(string token)
    {
        var httpContext = new DefaultHttpContext();

        httpContext.Request.Headers.Authorization = $"Bearer {token}";

        return httpContext;
    }

    private static ClaimsPrincipal User(string id, params (string Type, string Value)[] claims)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id), .. claims.Select(claim => new Claim(claim.Type, claim.Value))], "Test"));
}
