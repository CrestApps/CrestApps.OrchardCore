using System.Security.Claims;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// A password confirmed for a chat or a connected application holds for that connection and that person only, and a link
/// works only for the person it was made for.
/// </summary>
public sealed class ConnectionPasswordConfirmationTests
{
    private const string SignInCookie = "orchauth_default";

    private static readonly ClaimsPrincipal _lee = User("lee-id");

    private readonly MemoryDistributedCache _cache;
    private DateTime _now = new(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc);
    private string _link;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionPasswordConfirmationTests"/> class.
    /// </summary>
    public ConnectionPasswordConfirmationTests()
    {
        var clock = new Mock<ISystemClock>();

        clock.SetupGet(time => time.UtcNow).Returns(() => _now);
        _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions { Clock = clock.Object }));
    }

    [Fact]
    public async Task AConfirmedBrowser_IsConfirmedForThatSignInOnly()
    {
        // Arrange
        var token = await LinkAsync(Browser("first"), _lee);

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
        var token = await LinkAsync(Application("one"), user);

        // Act: the person confirms in the browser they are signed in to.
        var request = await Service(Browser("first")).ReadAsync(_lee, token, TestContext.Current.CancellationToken);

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
        var token = await LinkAsync(Browser("first"), _lee);

        // Act
        var read = await Service(Browser("second")).ReadAsync(sam, token, TestContext.Current.CancellationToken);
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
    public async Task ALink_ExpiresWithTheWindow()
    {
        // Arrange
        var token = await LinkAsync(Browser("first"), _lee);

        // Act
        _now = _now.AddMinutes(9);

        var inTime = await Service(Browser("first")).ReadAsync(_lee, token, TestContext.Current.CancellationToken);

        _now = _now.AddMinutes(2);

        var late = await Service(Browser("first")).ReadAsync(_lee, token, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(inTime);
        Assert.Null(late);
    }

    [Fact]
    public async Task ALink_IsShortEnoughToCopy()
    {
        // Act
        var first = await LinkAsync(Browser("first"), _lee);
        var second = await LinkAsync(Browser("first"), _lee);

        // Assert
        Assert.Matches("^[A-Za-z0-9_-]{22}$", first);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task ABrowserBehindAProxyThatSignsInItself_IsStillABrowser()
    {
        // Arrange: the header is the proxy's, and another one with each request.
        var httpContext = Browser("first");
        httpContext.Request.Headers.Authorization = "Basic b25l";

        var token = await LinkAsync(httpContext, _lee);

        // Act
        var request = await Service(Browser("first")).ReadAsync(_lee, token, TestContext.Current.CancellationToken);
        await Service(Browser("first")).ConfirmAsync(_lee, token, TestContext.Current.CancellationToken);
        httpContext.Request.Headers.Authorization = "Basic dHdv";

        // Assert
        Assert.True(request.IsBrowser);
        Assert.True(await IsConfirmedAsync(httpContext, _lee));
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
        Assert.Null(await Service(Browser("first")).GetConfirmationUrlAsync(anonymous, TestContext.Current.CancellationToken));
        Assert.Null(await Service(new DefaultHttpContext()).GetConfirmationUrlAsync(_lee, TestContext.Current.CancellationToken));
        Assert.Null(await Service(null).GetConfirmationUrlAsync(_lee, TestContext.Current.CancellationToken));
        Assert.False(await IsConfirmedAsync(Browser("first"), anonymous));
    }

    // The token of the link the service gives.
    private async Task<string> LinkAsync(HttpContext httpContext, ClaimsPrincipal user)
    {
        Assert.Equal("https://site.test/confirm", await Service(httpContext).GetConfirmationUrlAsync(user, TestContext.Current.CancellationToken));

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
