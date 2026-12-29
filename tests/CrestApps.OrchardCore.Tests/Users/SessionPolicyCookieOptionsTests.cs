using System.Security.Claims;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Models;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Users;

/// <summary>
/// What happens to a person's live connections and to an agent's queues when a session ends: by itself, because the
/// sign-in cookie's own events reject it, or because the person signs out. The sign-in cookie has one list of events that
/// every module adds to, so the order they were added in must not matter.
/// </summary>
public sealed class SessionPolicyCookieOptionsTests
{
    private const string UserId = "ana";

    private readonly DateTime _now = new(2026, 12, 28, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ACookieItsOwnEventsReject_ClosesTheSessionsLiveConnections()
    {
        // Arrange: a security stamp that changed, such as after a new password, is found by the cookie's own events.
        using var kit = new Kit(_now, rejects: true, policyFirst: true);

        // Act
        await kit.ValidateAsync(lastSeen: _now);

        // Assert: and nothing of the session is left for a connection that this request opens as a visitor.
        Assert.Equal(1, kit.Closed);
        Assert.False(kit.HttpContext.Items.ContainsKey(typeof(SignedInSession)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAgentWhoseSessionEndedByItself_KeepsTheirQueues_WhicheverModuleCameFirst(bool policyFirst)
    {
        // Arrange
        using var kit = new Kit(_now, rejects: false, policyFirst);

        // Act
        await kit.ValidateAsync(lastSeen: _now.AddMinutes(-31));

        // Assert: offline since they were last heard from, though the hub still knows the connection that is closing.
        Assert.Equal(1, kit.Closed);
        kit.Presence.Verify(manager => manager.SignOutAsync(It.IsAny<string>(), It.IsAny<AgentStateChangeContext>(), It.IsAny<CancellationToken>()), Times.Never);
        kit.Presence.Verify(manager => manager.MarkOfflineAsync(UserId, "session-expired", It.Is<AgentStateChangeContext>(change => change.ChangedUtc == kit.Agent.LastHeartbeatUtc), It.IsAny<CancellationToken>()), Times.Once);
        kit.Credentials.Verify(revoker => revoker.RevokeForUserAsync(UserId, "session-expired", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAgentAtWorkOnAnotherDevice_StaysAvailable_WhenAForgottenBrowserRunsOut(bool policyFirst)
    {
        // Arrange
        using var kit = new Kit(_now, rejects: false, policyFirst);
        kit.Agent.ConnectionIds.Add("phone");

        // Act
        await kit.ValidateAsync(lastSeen: _now.AddMinutes(-31));

        // Assert
        Assert.Equal(1, kit.Closed);
        kit.Presence.VerifyNoOtherCalls();
        kit.Credentials.Verify(revoker => revoker.RevokeForUserAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAgentWhoseCookieIsRejected_IsSignedOutOfTheirQueues_WhicheverModuleCameFirst(bool policyFirst)
    {
        // Arrange
        using var kit = new Kit(_now, rejects: true, policyFirst);

        // Act
        await kit.ValidateAsync(lastSeen: _now);

        // Assert
        kit.Presence.Verify(manager => manager.SignOutAsync(UserId, It.IsAny<AgentStateChangeContext>(), It.IsAny<CancellationToken>()), Times.Once);
        kit.Credentials.Verify(revoker => revoker.RevokeForUserAsync(UserId, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAgentWhoSignsOut_IsSignedOutOfTheirQueues_WhicheverModuleCameFirst(bool policyFirst)
    {
        // Arrange
        using var kit = new Kit(_now, rejects: false, policyFirst);
        await kit.ValidateAsync(lastSeen: _now);

        // Act
        await kit.SignOutAsync();

        // Assert
        Assert.Equal(1, kit.Closed);
        kit.Presence.Verify(manager => manager.SignOutAsync(UserId, It.IsAny<AgentStateChangeContext>(), It.IsAny<CancellationToken>()), Times.Once);
        kit.Credentials.Verify(revoker => revoker.RevokeForUserAsync(UserId, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(0, -600, true)]
    [InlineData(-29, -600, true)]
    [InlineData(-31, -600, false)]
    [InlineData(null, -600, false)]
    [InlineData(0, -721, false)]
    public async Task ACall_CountsAsActivity_UntilItEnds_ButNotPastTheAbsoluteLimit(int? lastOnCallMinute, int signedInMinute, bool goesOn)
    {
        // Arrange: a page's own request, 40 minutes after the person last did anything.
        using var kit = new Kit(_now, rejects: false, policyFirst: true, _now.AddMinutes(signedInMinute));
        kit.HttpContext.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new NotUserActivityAttribute()), "poll"));
        kit.Calls
            .Setup(source => source.GetLastActiveUtcAsync(UserId, _now.AddMinutes(-40), It.IsAny<CancellationToken>()))
            .ReturnsAsync(lastOnCallMinute is { } minute ? _now.AddMinutes(minute) : null);

        // Act
        var context = await kit.ValidateAsync(lastSeen: _now.AddMinutes(-40));

        // Assert: the cookie remembers the call, not the request.
        Assert.Equal(goesOn, context.Principal is not null);
        Assert.Equal(goesOn, context.ShouldRenew);
        Assert.Equal(goesOn ? 0 : 1, kit.Closed);

        if (goesOn)
        {
            Assert.Equal(new DateTimeOffset(_now.AddMinutes(lastOnCallMinute.Value)), SessionPolicy.Read(context.Properties, SessionPolicy.LastSeenKey));
        }
    }

    [Fact]
    public async Task WhenNobodyCanSayWhetherAPersonIsActive_TheSessionEnds_AndTheRequestGoesOn()
    {
        // Arrange
        using var kit = new Kit(_now, rejects: false, policyFirst: true);
        kit.Calls
            .Setup(source => source.GetLastActiveUtcAsync(UserId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("No connection"));

        // Act
        var context = await kit.ValidateAsync(lastSeen: _now.AddMinutes(-40));

        // Assert: signed out, rather than an error on every page, the sign-in page included.
        Assert.Null(context.Principal);
        Assert.Equal(1, kit.Closed);
    }

    [Fact]
    public async Task ASessionInUse_AsksNobodyAboutCalls()
    {
        // Arrange
        using var kit = new Kit(_now, rejects: false, policyFirst: true);

        // Act
        await kit.ValidateAsync(lastSeen: _now.AddMinutes(-20));

        // Assert
        kit.Calls.VerifyNoOtherCalls();
    }

    // The sign-in cookie with both modules' events, and one live connection of the session.
    private sealed class Kit : IDisposable
    {
        private readonly DateTimeOffset _signedIn;
        private readonly ServiceProvider _services;
        private readonly CookieAuthenticationOptions _options = new();
        private readonly AuthenticationScheme _scheme = new(IdentityConstants.ApplicationScheme, null, typeof(CookieAuthenticationHandler));
        private readonly ClaimsPrincipal _person = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId)], IdentityConstants.ApplicationScheme));

        public Kit(DateTime now, bool rejects, bool policyFirst, DateTime? signedIn = null)
        {
            _signedIn = signedIn ?? now.AddHours(-1);

            var settings = new SessionPolicySettings { IdleMinutes = 30, AbsoluteHours = 12 };
            var site = new SiteSettings();
            site.Put(settings);
            var sites = new Mock<ISiteService>();
            sites.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);
            Agent = new AgentSession { ItemId = "agent-session", UserId = UserId, ConnectionIds = ["page"], IsOnline = true, LastHeartbeatUtc = now.AddMinutes(-5) };
            var agents = new Mock<IAgentSessionManager>();
            agents.Setup(manager => manager.FindByUserIdAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(Agent);
            var authentication = new Mock<IAuthenticationService>();
            authentication
                .Setup(service => service.SignOutAsync(It.IsAny<HttpContext>(), IdentityConstants.ApplicationScheme, It.IsAny<AuthenticationProperties>()))
                .Returns(SignOutAsync);

            _services = new ServiceCollection()
                .AddLogging()
                .AddSingleton(sites.Object)
                .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == now))
                .AddSingleton(authentication.Object)
                .AddSingleton(TimeProvider.System)
                .AddSingleton<SessionConnections>()
                .AddSingleton(agents.Object)
                .AddSingleton(Presence.Object)
                .AddSingleton(Credentials.Object)
                .AddSingleton(Calls.Object)
                .BuildServiceProvider();
            HttpContext = new DefaultHttpContext { RequestServices = _services };

            // As ASP.NET Core Identity's security stamp check does.
            _options.Events.OnValidatePrincipal = async context =>
            {
                if (rejects)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                }
            };

            IPostConfigureOptions<CookieAuthenticationOptions>[] modules = [new SessionPolicyCookieOptions(), new ContactCenterAgentSignOutCookieConfiguration()];

            foreach (var module in policyFirst ? modules : [.. modules.Reverse()])
            {
                module.PostConfigure(IdentityConstants.ApplicationScheme, _options);
            }

            // Connected a moment ago, so its own timer isn't due.
            _services.GetRequiredService<SessionConnections>().Add(new SignedInSession(UserId, _signedIn, DateTimeOffset.UtcNow, new SessionPolicySettings()), "page", () => Closed++);
        }

        public AgentSession Agent { get; }

        public Mock<IAgentPresenceManager> Presence { get; } = new();

        public Mock<ISoftPhoneCredentialRevoker> Credentials { get; } = new();

        public Mock<ISessionActivitySource> Calls { get; } = new();

        public DefaultHttpContext HttpContext { get; }

        public int Closed { get; private set; }

        public async Task<CookieValidatePrincipalContext> ValidateAsync(DateTimeOffset lastSeen)
        {
            var properties = new AuthenticationProperties();
            SessionPolicy.Write(properties, SessionPolicy.SignedInKey, _signedIn);
            SessionPolicy.Write(properties, SessionPolicy.LastSeenKey, lastSeen);
            var context = new CookieValidatePrincipalContext(HttpContext, _scheme, _options, new AuthenticationTicket(_person, properties, _scheme.Name));

            await _options.Events.ValidatePrincipal(context);

            // Known to the rest of the request once the cookie was accepted.
            if (context.Principal is { } principal)
            {
                HttpContext.User = principal;
            }

            return context;
        }

        public Task SignOutAsync()
            => _options.Events.SigningOut(new CookieSigningOutContext(HttpContext, _scheme, _options, new AuthenticationProperties(), new CookieOptions()));

        public void Dispose() => _services.Dispose();
    }
}
