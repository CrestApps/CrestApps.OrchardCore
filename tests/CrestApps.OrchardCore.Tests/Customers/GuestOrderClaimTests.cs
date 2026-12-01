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
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Settings;
using OrchardCore.Users;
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

    public GuestOrderClaimTests()
    {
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

        Assert.Equal(GuestOrderClaimResult.Claimed, result);
        Assert.True(UserEmailOwnership.IsVerified(account.Properties, account.Email));
        _recorder.Verify(recorder => recorder.RecordAsync(account, true, It.IsAny<CancellationToken>()), Times.Once);
        _merge.Verify(merge => merge.MergeVerifiedGuestsAsync("user-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ALinkForAnotherUser_ProvesNothing()
    {
        var claims = CreateClaims();
        var token = claims.CreateToken(User("user-1", "pat@example.com"));
        var other = User("user-2", "pat@example.com");

        Assert.Equal(GuestOrderClaimResult.InvalidLink, await claims.ClaimAsync(other, token, Password, TestContext.Current.CancellationToken));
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

        Assert.Equal(GuestOrderClaimResult.InvalidLink, await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken));
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task ALinkPastItsLifetime_ProvesNothing()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var token = claims.CreateToken(account);

        _clock.UtcNow += GuestOrderClaims.LinkLifetime + TimeSpan.FromMinutes(1);

        Assert.Equal(GuestOrderClaimResult.InvalidLink, await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken));
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task ALinkUsedAlready_ProvesNothingAgain()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var token = claims.CreateToken(account);

        Assert.Equal(GuestOrderClaimResult.Claimed, await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken));

        // Proved: nothing more to do.
        Assert.Equal(GuestOrderClaimResult.AlreadyConfirmed, await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken));

        // Even were the proof lost (the address changed and changed back), the rotated stamp ends the link.
        account.Properties.Remove(UserEmailOwnership.PropertyName);
        Assert.Equal(GuestOrderClaimResult.InvalidLink, await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken));

        _recorder.Verify(recorder => recorder.RecordAsync(It.IsAny<User>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Once);
        _merge.Verify(merge => merge.MergeVerifiedGuestsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ATokenSignedForAnotherPurpose_ProvesNothing()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var forged = SignedLinkDoubles.Tokens(_protection, _clock).Protect("Orders.View", "{\"UserId\":\"user-1\"}", TimeSpan.FromDays(1));

        Assert.Equal(GuestOrderClaimResult.InvalidLink, await claims.ClaimAsync(account, forged, Password, TestContext.Current.CancellationToken));
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task AnAccountWithAPassword_MustTypeIt_AndAWrongOneCountsTowardTheLockout()
    {
        var account = User("user-1", "pat@example.com");
        var claims = CreateClaims();
        var token = claims.CreateToken(account);

        Assert.Equal(GuestOrderClaimResult.PasswordRequired, await claims.ClaimAsync(account, token, null, TestContext.Current.CancellationToken));
        Assert.Equal(GuestOrderClaimResult.WrongPassword, await claims.ClaimAsync(account, token, "not it", TestContext.Current.CancellationToken));

        _userManager.Verify(manager => manager.AccessFailedAsync(account), Times.Once);
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task AnAccountThatSignsInOnlyThroughAProvider_IsSentToTheConfirmationPage()
    {
        var account = User("user-1", "pat@example.com", password: false);
        account.LoginInfos.Add(new UserLoginInfo("Google", "google-key", "Google"));
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimResult.UseConfirmationPage, await claims.ClaimAsync(account, claims.CreateToken(account), null, TestContext.Current.CancellationToken));
        AssertNothingRecorded(account);
    }

    [Fact]
    public async Task AnAccountWithNoCredentials_ClaimsWithoutAPassword()
    {
        var account = User("user-1", "pat@example.com", password: false);
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimResult.Claimed, await claims.ClaimAsync(account, claims.CreateToken(account), null, TestContext.Current.CancellationToken));
        _recorder.Verify(recorder => recorder.RecordAsync(account, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Requesting_EmailsALinkToTheAccountsAddress_ThatTheClaimAccepts()
    {
        var account = User("user-1", "pat@example.com");
        _customers.Setup(store => store.ListGuestsByEmailAsync("pat@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Customer { ItemId = "guest-1", Email = "pat@example.com" }]);
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimRequestResult.Requested, await claims.RequestAsync(account, "network", TestContext.Current.CancellationToken));

        var (email, content) = Assert.Single(_sent);
        Assert.Equal("pat@example.com", email.To);
        Assert.Equal(GuestOrderClaimConstants.EmailKind, email.Kind);

        var url = content.Values["Url"];
        Assert.StartsWith("https://store.test/account/orders/claim/confirm?token=", url, StringComparison.Ordinal);
        Assert.Contains(url, content.Text, StringComparison.Ordinal);

        var token = Uri.UnescapeDataString(url[(url.IndexOf('=') + 1)..]);
        Assert.Equal(GuestOrderClaimResult.Claimed, await claims.ClaimAsync(account, token, Password, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Requesting_WithNoGuestOrders_SendsNothing_AndAnswersTheSame()
    {
        _customers.Setup(store => store.ListGuestsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimRequestResult.Requested, await claims.RequestAsync(User("user-1", "pat@example.com"), "network", TestContext.Current.CancellationToken));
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

        Assert.Equal(GuestOrderClaimRequestResult.TooManyRequests, await claims.RequestAsync(User("user-1", "pat@example.com"), "network", TestContext.Current.CancellationToken));
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Requesting_ForAProvedAddress_SendsNothing()
    {
        var account = User("user-1", "pat@example.com");
        UserEmailOwnership.MarkVerified(account.Properties, account.Email, _clock.UtcNow);
        var claims = CreateClaims();

        Assert.Equal(GuestOrderClaimRequestResult.AlreadyConfirmed, await claims.RequestAsync(account, "network", TestContext.Current.CancellationToken));
        Assert.Empty(_sent);
    }

    private void AssertNothingRecorded(User account)
    {
        Assert.False(UserEmailOwnership.IsVerified(account.Properties, account.Email));
        _recorder.Verify(recorder => recorder.RecordAsync(It.IsAny<User>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
        _merge.Verify(merge => merge.MergeVerifiedGuestsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private GuestOrderClaims CreateClaims()
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.BaseUrl).Returns("https://store.test");

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var links = new Mock<LinkGenerator>();
        links.Setup(value => value.GetPathByAddress(It.IsAny<RouteValuesAddress>(), It.IsAny<RouteValueDictionary>(), It.IsAny<PathString>(), It.IsAny<FragmentString>(), It.IsAny<LinkOptions>()))
            .Returns((RouteValuesAddress _, RouteValueDictionary values, PathString _, FragmentString _, LinkOptions _) => $"/account/orders/claim/confirm?token={Uri.EscapeDataString((string)values["token"])}");

        var localizer = new Mock<IStringLocalizer<GuestOrderClaims>>();
        localizer.Setup(value => value[It.IsAny<string>()]).Returns((string name) => new LocalizedString(name, name));

        return new GuestOrderClaims(
            SignedLinkDoubles.Tokens(_protection, _clock),
            _userManager.Object,
            _recorder.Object,
            _merge.Object,
            _customers.Object,
            _limiter.Object,
            _emails.Object,
            SignedLinkDoubles.Urls(siteService.Object, links.Object),
            NullLogger<GuestOrderClaims>.Instance,
            localizer.Object);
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
}
