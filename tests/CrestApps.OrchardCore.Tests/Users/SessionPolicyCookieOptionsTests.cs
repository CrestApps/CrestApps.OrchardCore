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

        // Assert: their connections close, which takes them out of routing. The cleanup of agent sessions does the rest.
        Assert.Equal(1, kit.Closed);
        kit.Presence.Verify(manager => manager.SignOutAsync(It.IsAny<string>(), It.IsAny<AgentStateChangeContext>(), It.IsAny<CancellationToken>()), Times.Never);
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

    // The sign-in cookie with both modules' events, and one live connection of the session.
    private sealed class Kit : IDisposable
    {
        private readonly DateTimeOffset _signedIn;
        private readonly ServiceProvider _services;
        private readonly CookieAuthenticationOptions _options = new();
        private readonly AuthenticationScheme _scheme = new(IdentityConstants.ApplicationScheme, null, typeof(CookieAuthenticationHandler));
        private readonly ClaimsPrincipal _person = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId)], IdentityConstants.ApplicationScheme));

        public Kit(DateTime now, bool rejects, bool policyFirst)
        {
            _signedIn = now.AddHours(-1);

            var settings = new SessionPolicySettings { IdleMinutes = 30, AbsoluteHours = 12 };
            var sites = new Mock<ISiteService>();
            sites.Setup(site => site.GetSettingsAsync<SessionPolicySettings>()).ReturnsAsync(settings);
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
                .AddSingleton(Presence.Object)
                .AddSingleton(Credentials.Object)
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

        public Mock<IAgentPresenceManager> Presence { get; } = new();

        public Mock<ISoftPhoneCredentialRevoker> Credentials { get; } = new();

        public DefaultHttpContext HttpContext { get; }

        public int Closed { get; private set; }

        public async Task ValidateAsync(DateTimeOffset lastSeen)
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
        }

        public Task SignOutAsync()
            => _options.Events.SigningOut(new CookieSigningOutContext(HttpContext, _scheme, _options, new AuthenticationProperties(), new CookieOptions()));

        public void Dispose() => _services.Dispose();
    }
}
