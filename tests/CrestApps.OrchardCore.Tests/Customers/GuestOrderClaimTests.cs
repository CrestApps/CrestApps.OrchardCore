using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Customers;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Events;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Customers;

/// <summary>
/// SEC-C3: the guest-order claim link (token purpose <c>Customers.GuestClaim</c>). It is e-mailed to the account's
/// address, and following it, signed in as the same user with the address unchanged, proves the address and merges the
/// guest orders. A link for another user, for a changed address, past its lifetime or used already proves nothing.
/// </summary>
public sealed class GuestOrderClaimTests
{
    private const string Password = "Password1!";

    private readonly TestClock _clock = new(DateTime.UtcNow);
    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly Mock<UserManager<IUser>> _userManager = new(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);
    private readonly Mock<IEmailOwnershipRecorder> _recorder = new();
    private readonly Mock<ICustomerMergeService> _merge = new();
    private readonly Mock<ICustomerStore> _customers = new();
    private readonly Mock<IAttemptLimiter> _limiter = new();
    private readonly Mock<ICommerceEmailSender> _emails = new();
    private readonly List<(CommerceEmail Email, CommerceEmailContent Content)> _sent = [];
    private readonly Mock<SignInManager<IUser>> _signInManager;
    private readonly Mock<ILoginFormEvent> _loginFormEvent = new();
    private readonly DeferredResponseFeature _response = new();
    private GuestOrderClaimLinks _links;
    private readonly ListLogger<GuestOrderClaimLinks> _linkLogs = new();

    public GuestOrderClaimTests()
    {
        _signInManager = new Mock<SignInManager<IUser>>(
            _userManager.Object,
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IUserClaimsPrincipalFactory<IUser>>(),
            null,
            null,
            null,
            null);
        _signInManager.Setup(manager => manager.SignInAsync(It.IsAny<IUser>(), It.IsAny<bool>(), It.IsAny<string>())).Returns(Task.CompletedTask);
        _loginFormEvent.Setup(handler => handler.LoggedInAsync(It.IsAny<IUser>())).Returns(Task.CompletedTask);

        _userManager.Setup(manager => manager.CheckPasswordAsync(It.IsAny<IUser>(), It.IsAny<string>()))
            .ReturnsAsync((IUser _, string password) => password == Password);

        // The proof, as the Users module records it: the address is marked proved and the security stamp rotates.
        _recorder.Setup(recorder => recorder.RecordAsync(It.IsAny<User>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User account, bool _, CancellationToken _) =>
            {
                UserEmailOwnership.MarkVerified(account.Properties, account.Email, _clock.UtcNow);
                account.EmailConfirmed = true;
                account.SecurityStamp = Guid.NewGuid().ToString("N");

                return EmailProofResult.SignInsEnded;
            });

        _recorder.Setup(recorder => recorder.ValidateLoginAsProvedAsync(It.IsAny<User>(), It.IsAny<IEnumerable<ILoginFormEvent>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IActionResult)null);

        _limiter.Setup(limiter => limiter.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(true, 1, TimeSpan.Zero));

        _emails.SetupGet(sender => sender.CanSend).Returns(true);
        _emails.Setup(sender => sender.SendAsync(It.IsAny<CommerceEmail>(), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (CommerceEmail email, Func<CancellationToken, Task<CommerceEmailContent>> build, CancellationToken token) =>
            {
                _sent.Add((email, await build(token)));

                return true;
            });
    }

    [Fact]
    public async Task TheLink_ProvesTheAddress_AndMergesTheGuestOrders()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var token = claims.CreateToken(account);

        var result = await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken);

        Assert.Equal(GuestOrderClaimResult.Claimed, result.Result);
        Assert.True(UserEmailOwnership.IsVerified(account.Properties, account.Email));
        _recorder.Verify(recorder => recorder.RecordAsync(account, true, It.IsAny<CancellationToken>()), Times.Once);
        _merge.Verify(merge => merge.MergeVerifiedGuestsAsync("user-1", It.IsAny<CancellationToken>()), Times.Once);

        // S6: the browser is signed in again and the sign-in is raised, as in every other proof flow.
        _signInManager.Verify(manager => manager.SignInAsync(account, false, null), Times.Once);
        _loginFormEvent.Verify(handler => handler.LoggedInAsync(account), Times.Once);
    }

    /// <summary>
    /// S6: the login policies are asked before the proof, as every proof flow does. An account a policy refuses now
    /// (a linked user, or one disabled after it signed in) gets the policy's answer, no proof and no new sign-in.
    /// </summary>
    [Fact]
    public async Task AnAccountALoginPolicyRefuses_GetsNoProof_AndNoNewSignIn()
    {
        var account = User("user-1", "pat@example.com");
        var refusal = new ForbidResult();
        _recorder.Setup(recorder => recorder.ValidateLoginAsProvedAsync(account, It.IsAny<IEnumerable<ILoginFormEvent>>(), It.IsAny<CancellationToken>())).ReturnsAsync(refusal);
        var claims = CreateClaims();

        var outcome = await claims.ClaimAsync(account, claims.CreateToken(account), Password, TestContext.Current.CancellationToken);

        Assert.Equal(GuestOrderClaimResult.LoginRefused, outcome.Result);
        Assert.Same(refusal, outcome.LoginRefusal);
        AssertNothingRecorded(account);
        _signInManager.Verify(manager => manager.SignInAsync(It.IsAny<IUser>(), It.IsAny<bool>(), It.IsAny<string>()), Times.Never);
        _loginFormEvent.Verify(handler => handler.LoggedInAsync(It.IsAny<IUser>()), Times.Never);
    }

    [Fact]
    public async Task ALinkForAnotherUser_ProvesNothing()
    {
        var claims = CreateClaims();
        var token = claims.CreateToken(User("user-1", "pat@example.com"));
        var other = User("user-2", "pat@example.com");

        Assert.Equal(GuestOrderClaimResult.InvalidLink, (await claims.ClaimAsync(other, token, Password, TestContext.Current.CancellationToken)).Result);
        AssertNothingRecorded(other);
    }

    [Fact]
    public async Task ALinkSentBeforeTheAddressChanged_ProvesNothing()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var token = claims.CreateToken(account);

        // Orchard Core's profile editor changes the address without rotating the security stamp.
        account.Email = "someone.else@example.com";

        Assert.Equal(GuestOrderClaimResult.InvalidLink, (await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken)).Result);
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task ALinkPastItsLifetime_ProvesNothing()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var token = claims.CreateToken(account);

        _clock.UtcNow += GuestOrderClaims.LinkLifetime + TimeSpan.FromMinutes(1);

        Assert.Equal(GuestOrderClaimResult.InvalidLink, (await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken)).Result);
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task ALinkUsedAlready_ProvesNothingAgain()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var token = claims.CreateToken(account);

        Assert.Equal(GuestOrderClaimResult.Claimed, (await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken)).Result);

        // Proved: nothing more to do.
        Assert.Equal(GuestOrderClaimResult.AlreadyConfirmed, (await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken)).Result);

        // Even were the proof lost (the address changed and changed back), the rotated stamp ends the link.
        account.Properties.Remove(UserEmailOwnership.PropertyName);
        Assert.Equal(GuestOrderClaimResult.InvalidLink, (await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken)).Result);

        _recorder.Verify(recorder => recorder.RecordAsync(It.IsAny<User>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Once);
        _merge.Verify(merge => merge.MergeVerifiedGuestsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ATokenSignedForAnotherPurpose_ProvesNothing()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var forged = SignedLinkDoubles.Tokens(_protection, _clock).Protect("Orders.View", "{\"UserId\":\"user-1\"}", TimeSpan.FromDays(1));

        Assert.Equal(GuestOrderClaimResult.InvalidLink, (await claims.ClaimAsync(account, forged, Password, TestContext.Current.CancellationToken)).Result);
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task AnAccountWithAPassword_MustTypeIt_AndAWrongOneCountsTowardTheLockout()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var token = claims.CreateToken(account);

        Assert.Equal(GuestOrderClaimResult.PasswordRequired, (await claims.ClaimAsync(account, token, null, TestContext.Current.CancellationToken)).Result);
        Assert.Equal(GuestOrderClaimResult.WrongPassword, (await claims.ClaimAsync(account, token, "not it", TestContext.Current.CancellationToken)).Result);

        _userManager.Verify(manager => manager.AccessFailedAsync(account), Times.Once);
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task AnAccountThatSignsInOnlyThroughAProvider_IsSentToTheConfirmationPage()
    {
        var account = User("user-1", "pat@example.com", password: false);
        account.LoginInfos.Add(new UserLoginInfo("Google", "google-key", "Google"));
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimResult.UseConfirmationPage, (await claims.ClaimAsync(account, claims.CreateToken(account), null, TestContext.Current.CancellationToken)).Result);
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task AnAccountWithNoCredentials_ClaimsWithoutAPassword()
    {
        var account = User("user-1", "pat@example.com", password: false);
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimResult.Claimed, (await claims.ClaimAsync(account, claims.CreateToken(account), null, TestContext.Current.CancellationToken)).Result);
        _recorder.Verify(recorder => recorder.RecordAsync(account, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Requesting_EmailsALinkToTheAccountsAddress_ThatTheClaimAccepts()
    {
        var account = User("user-1", "pat@example.com");
        _customers.Setup(store => store.ListGuestsByEmailAsync("pat@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Customer { ItemId = "guest-1", Email = "pat@example.com" }]);
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimRequestResult.Requested, await _links.RequestAsync(account, "network", TestContext.Current.CancellationToken));

        // S7: the request returns before anything is looked up or sent; the e-mail goes after the response.
        Assert.Empty(_sent);
        _customers.Verify(store => store.ListGuestsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        await CompleteResponseAsync();

        var (email, content) = Assert.Single(_sent);
        Assert.Equal("pat@example.com", email.To);
        Assert.Equal(GuestOrderClaimConstants.EmailKind, email.Kind);

        var url = content.Values["Url"];
        Assert.StartsWith("https://store.test/account/orders/claim/confirm?token=", url, StringComparison.Ordinal);
        Assert.Contains(url, content.Text, StringComparison.Ordinal);

        var token = Uri.UnescapeDataString(url[(url.IndexOf('=') + 1)..]);
        Assert.Equal(GuestOrderClaimResult.Claimed, (await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken)).Result);
    }

    [Fact]
    public async Task Requesting_WithNoGuestOrders_SendsNothing_AndAnswersTheSame()
    {
        _customers.Setup(store => store.ListGuestsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimRequestResult.Requested, await _links.RequestAsync(User("user-1", "pat@example.com"), "network", TestContext.Current.CancellationToken));

        // S7: the request does the same work as when guest orders exist (the link is built, the rest waits for the
        // response), so its timing doesn't tell; after the response nothing is sent.
        Assert.Single(_response.Completed);
        _customers.Verify(store => store.ListGuestsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        await CompleteResponseAsync();

        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Requesting_WithNoBaseUrl_SendsNoLinkBuiltFromTheRequestsHost()
    {
        // Arrange: guest orders exist, but the site has no base URL. The account holder sends this request, so a link
        // built from its Host would carry the address owner's token to a server they chose.
        _customers.Setup(store => store.ListGuestsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Customer { ItemId = "guest-1", Email = "pat@example.com" }]);
        CreateClaims(baseUrl: null);

        // Act
        var result = await _links.RequestAsync(User("user-1", "pat@example.com"), "network", TestContext.Current.CancellationToken);

        // Assert: the answer doesn't change, and nothing is scheduled or sent.
        Assert.Equal(GuestOrderClaimRequestResult.Requested, result);
        Assert.Empty(_response.Completed);
        Assert.Empty(_sent);
    }

    /// <summary>
    /// Nothing retries a claim link that couldn't be sent, so the log says it isn't sent again and the user can ask for a
    /// new one, rather than the after-response work's message that a background task retries it.
    /// </summary>
    [Fact]
    public async Task ALinkThatCantBeSent_IsLoggedAsNotSentAgain()
    {
        _customers.Setup(store => store.ListGuestsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Customer { ItemId = "guest-1", Email = "pat@example.com" }]);
        _emails.Setup(sender => sender.SendAsync(It.IsAny<CommerceEmail>(), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        CreateClaims();

        await _links.RequestAsync(User("user-1", "pat@example.com"), "network", TestContext.Current.CancellationToken);
        await CompleteResponseAsync();

        var (level, message) = Assert.Single(_linkLogs.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Equal(GuestOrderClaimLinks.NotSentMessage, message);
    }

    [Fact]
    public async Task ALookupThatFails_IsLoggedAsNotSentAgain_NotAsRetried()
    {
        _customers.Setup(store => store.ListGuestsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The store is down."));
        CreateClaims();

        await _links.RequestAsync(User("user-1", "pat@example.com"), "network", TestContext.Current.CancellationToken);
        await CompleteResponseAsync();

        var (level, message) = Assert.Single(_linkLogs.Entries);
        Assert.Equal(LogLevel.Error, level);
        Assert.Equal(GuestOrderClaimLinks.NotSentMessage, message);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Requesting_IsLimited_AndSendsNothingPastTheLimit()
    {
        _customers.Setup(store => store.ListGuestsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Customer { ItemId = "guest-1", Email = "pat@example.com" }]);
        _limiter.Setup(limiter => limiter.AcquireAsync(GuestOrderClaimConstants.UserAttemptPolicy, "user-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(30)));
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimRequestResult.TooManyRequests, await _links.RequestAsync(User("user-1", "pat@example.com"), "network", TestContext.Current.CancellationToken));
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Requesting_ForAProvedAddress_SendsNothing()
    {
        var account = User("user-1", "pat@example.com");
        UserEmailOwnership.MarkVerified(account.Properties, account.Email, _clock.UtcNow);
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimRequestResult.AlreadyConfirmed, await _links.RequestAsync(account, "network", TestContext.Current.CancellationToken));
        Assert.Empty(_sent);
    }

    private void AssertNothingRecorded(User account)
    {
        Assert.False(UserEmailOwnership.IsVerified(account.Properties, account.Email));
        _recorder.Verify(recorder => recorder.RecordAsync(It.IsAny<User>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
        _merge.Verify(merge => merge.MergeVerifiedGuestsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private GuestOrderClaims CreateClaims(string baseUrl = "https://store.test")
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.BaseUrl).Returns(baseUrl);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var links = new Mock<LinkGenerator>();
        links.Setup(value => value.GetPathByAddress(It.IsAny<RouteValuesAddress>(), It.IsAny<RouteValueDictionary>(), It.IsAny<PathString>(), It.IsAny<FragmentString>(), It.IsAny<LinkOptions>()))
            .Returns((RouteValuesAddress _, RouteValueDictionary values, PathString _, FragmentString _, LinkOptions _) => $"/account/orders/claim/confirm?token={Uri.EscapeDataString((string)values["token"])}");

        var localizer = new Mock<IStringLocalizer<GuestOrderClaimLinks>>();
        localizer.Setup(value => value[It.IsAny<string>()]).Returns((string name) => new LocalizedString(name, name));

        var services = new ServiceCollection();
        services.AddSingleton(_ => _links);

        var shellContext = new ShellContext
        {
            Settings = new ShellSettings { Name = "Default" },
            ServiceProvider = services.BuildServiceProvider(),
            IsActivated = true,
        };

        var shellHost = new Mock<IShellHost>();
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(shellContext));

        var features = new FeatureCollection();
        features.Set<IHttpRequestFeature>(new HttpRequestFeature());
        features.Set<IHttpResponseFeature>(_response);

        var claims = new GuestOrderClaims(
            SignedLinkDoubles.Tokens(_protection, _clock),
            _userManager.Object,
            _recorder.Object,
            _merge.Object,
            _signInManager.Object,
            [_loginFormEvent.Object],
            NullLogger<GuestOrderClaims>.Instance);

        // Asking for a link and sending it, which runs after the response in a scope of its own.
        _links = new GuestOrderClaimLinks(
            claims,
            _customers.Object,
            _limiter.Object,
            _emails.Object,
            SignedLinkDoubles.Urls(siteService.Object, links.Object),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext(features) },
            shellHost.Object,
            shellContext.Settings,
            _linkLogs,
            localizer.Object);

        return claims;
    }

    // The response is sent: what was scheduled to run after it runs now.
    private async Task CompleteResponseAsync()
    {
        foreach (var (callback, state) in _response.Completed)
        {
            await callback(state);
        }
    }

    private static User User(string userId, string email, bool password = true)
        => new()
        {
            UserId = userId,
            UserName = userId,
            Email = email,
            EmailConfirmed = true,
            SecurityStamp = "stamp-" + userId,
            PasswordHash = password ? "hash" : null,
        };

    /// <summary>
    /// A response that hasn't started and keeps what is to run once it is sent.
    /// </summary>
    private sealed class DeferredResponseFeature : HttpResponseFeature
    {
        public List<(Func<object, Task> Callback, object State)> Completed { get; } = [];

        public override bool HasStarted => false;

        public override void OnCompleted(Func<object, Task> callback, object state)
            => Completed.Add((callback, state));
    }

    /// <summary>
    /// Keeps what is logged, by level and message.
    /// </summary>
    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}
