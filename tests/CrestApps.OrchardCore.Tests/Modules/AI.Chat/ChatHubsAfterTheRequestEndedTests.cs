using System.Reflection;
using System.Security.Claims;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Hubs;
using CrestApps.OrchardCore.AI.Chat.Interactions.Hubs;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

/// <summary>
/// An answer goes on after its page is gone, so the chat hubs are asked for the time, and for what the caller may use,
/// when the request of the connection has ended. Reading anything from that request throws then, and the answer is lost.
/// </summary>
public sealed class ChatHubsAfterTheRequestEndedTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 23, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public void TheRequest_CannotBeReadAnymore()
    {
        // The other tests prove nothing when the request they use is still readable.
        var httpContext = CreateContext(new ClaimsPrincipal()).GetHttpContext();

        Assert.NotNull(httpContext);
        Assert.Throws<ObjectDisposedException>(() => httpContext.RequestServices);
        Assert.Throws<ObjectDisposedException>(() => httpContext.User);
    }

    [Fact]
    public void AIChatHub_GetUtcNow_ReturnsTheTime()
    {
        using var hub = CreateAIChatHub(new ClaimsPrincipal());

        Assert.Equal(_now.UtcDateTime, Invoke<DateTime>(hub, "GetUtcNow"));
    }

    [Fact]
    public void ChatInteractionHub_GetUtcNow_ReturnsTheTime()
    {
        using var hub = CreateChatInteractionHub(new ClaimsPrincipal());

        Assert.Equal(_now.UtcDateTime, Invoke<DateTime>(hub, "GetUtcNow"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AIChatHub_AuthorizeProfile_ChecksTheUserOfTheConnection(bool isAllowed)
    {
        // Arrange
        var user = CreateUser();
        var profile = new AIProfile { ItemId = "profile-1", Name = "support" };
        var authorizationService = CreateAuthorizationService(user, profile, isAllowed);
        using var services = new ServiceCollection()
            .AddSingleton(authorizationService)
            .AddSingleton<AIChatProfileAccessEvaluator>()
            .AddSingleton<IAIUserSignInCheck>(new SignInCheck(user))
            .BuildServiceProvider();
        using var hub = CreateAIChatHub(user);

        // Act
        var isAuthorized = await Invoke<Task<bool>>(hub, "AuthorizeProfileAsync", services, profile);

        // Assert
        Assert.Equal(isAllowed, isAuthorized);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChatInteractionHub_Authorize_ChecksTheUserOfTheConnection(bool isAllowed)
    {
        // Arrange
        var user = CreateUser();
        var interaction = new ChatInteraction { ItemId = "interaction-1" };
        var authorizationService = CreateAuthorizationService(user, interaction, isAllowed);
        using var services = new ServiceCollection()
            .AddSingleton(authorizationService)
            .AddSingleton<IAIUserSignInCheck>(new SignInCheck(user))
            .BuildServiceProvider();
        using var hub = CreateChatInteractionHub(user);

        // Act
        var isAuthorized = await Invoke<Task<bool>>(hub, "AuthorizeAsync", services, interaction);

        // Assert
        Assert.Equal(isAllowed, isAuthorized);
    }

    [Fact]
    public async Task AIChatHub_FindsTheCallersSession_WhenTheRequestIsOver()
    {
        // The session manager finds a session for the caller of the request, so it finds nothing here. A message that
        // waited for an earlier answer while its page went away has to reach the caller's chat all the same.
        var session = new AIChatSession { SessionId = "session-1", ProfileId = "profile-1", UserId = "user-1" };
        using var services = CreateSessionServices(session, httpContextAccessor: null);
        using var hub = CreateAIChatHub(CreateUser());

        var found = await Invoke<Task<AIChatSession>>(hub, "FindSessionAfterTheRequestEndedAsync", services, "session-1", new AIProfile { ItemId = "profile-1" });

        Assert.Same(session, found);
    }

    [Theory]
    [InlineData("someone-else", null, "profile-1")]
    [InlineData(null, "visitor-1", "profile-1")]
    [InlineData(null, null, "profile-1")]
    [InlineData("user-1", null, "another-profile")]
    public async Task AIChatHub_DoesNotFindASessionOfSomeoneElseOrAnotherProfile_WhenTheRequestIsOver(string userId, string clientId, string profileId)
    {
        var session = new AIChatSession { SessionId = "session-1", ProfileId = profileId, UserId = userId, ClientId = clientId };
        using var services = CreateSessionServices(session, httpContextAccessor: null);
        using var hub = CreateAIChatHub(CreateUser());

        var found = await Invoke<Task<AIChatSession>>(hub, "FindSessionAfterTheRequestEndedAsync", services, "session-1", new AIProfile { ItemId = "profile-1" });

        Assert.Null(found);
    }

    [Fact]
    public async Task AIChatHub_LeavesTheSessionToTheSessionManager_WhileTheRequestCanBeRead()
    {
        var session = new AIChatSession { SessionId = "session-1", ProfileId = "profile-1", UserId = "user-1" };
        var httpContextAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        using var services = CreateSessionServices(session, httpContextAccessor);
        using var hub = CreateAIChatHub(CreateUser());

        var found = await Invoke<Task<AIChatSession>>(hub, "FindSessionAfterTheRequestEndedAsync", services, "session-1", new AIProfile { ItemId = "profile-1" });

        Assert.Null(found);
    }

    // The session manager as it answers once the request is over: the lookup for the caller finds nothing, and the
    // lookup by id alone finds the session.
    private static ServiceProvider CreateSessionServices(AIChatSession session, IHttpContextAccessor httpContextAccessor)
    {
        var sessionManager = new Mock<IAIChatSessionManager>();

        sessionManager
            .Setup(manager => manager.FindByIdAsync(session.SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var services = new ServiceCollection().AddSingleton(sessionManager.Object);

        if (httpContextAccessor is not null)
        {
            services.AddSingleton(httpContextAccessor);
        }

        return services.BuildServiceProvider();
    }

    private static ClaimsPrincipal CreateUser()
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "Test"));

    // Only this user with this resource gets the wanted result. Everyone else gets the opposite one.
    private static IAuthorizationService CreateAuthorizationService(ClaimsPrincipal user, object resource, bool isAllowed)
    {
        var authorizationService = new Mock<IAuthorizationService>();

        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal caller, object target, IEnumerable<IAuthorizationRequirement> _) =>
                (ReferenceEquals(caller, user) && ReferenceEquals(target, resource)) == isAllowed
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        return authorizationService.Object;
    }

    private static AIChatHub CreateAIChatHub(ClaimsPrincipal user)
        => new(Mock.Of<IServiceProvider>(), new FixedTimeProvider(), NullLogger<AIChatHub>.Instance, new PassThroughStringLocalizer<AIChatHub>())
        {
            Context = CreateContext(user),
        };

    private static ChatInteractionHub CreateChatInteractionHub(ClaimsPrincipal user)
        => new(Mock.Of<IServiceProvider>(), new FixedTimeProvider(), NullLogger<ChatInteractionHub>.Instance, new PassThroughStringLocalizer<ChatInteractionHub>())
        {
            Context = CreateContext(user),
        };

    private static HubCallerContext CreateContext(ClaimsPrincipal user)
    {
        // What ASP.NET Core does with the context of a request that ended.
        var httpContext = new DefaultHttpContext { User = user };
        httpContext.Uninitialize();

        var httpContextFeature = new Mock<IHttpContextFeature>();
        httpContextFeature.SetupGet(feature => feature.HttpContext).Returns(httpContext);

        var features = new FeatureCollection();
        features.Set(httpContextFeature.Object);

        var context = new Mock<HubCallerContext>();
        context.SetupGet(c => c.ConnectionId).Returns("connection-1");
        context.SetupGet(c => c.ConnectionAborted).Returns(new CancellationToken(canceled: true));
        context.SetupGet(c => c.Features).Returns(features);
        context.SetupGet(c => c.User).Returns(user);

        return context.Object;
    }

    // The hooks are protected, and the chat interaction hub is sealed, so a derived test hub cannot expose them.
    private static TResult Invoke<TResult>(Hub hub, string method, params object[] arguments)
        => (TResult)hub.GetType()
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(hub, arguments);

    // Reads the account from the store, as the real one does, so a token canceled with the connection ends it.
    private sealed class SignInCheck : IAIUserSignInCheck
    {
        private readonly ClaimsPrincipal _user;

        public SignInCheck(ClaimsPrincipal user)
        {
            _user = user;
        }

        public ValueTask<bool> IsCurrentAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return ValueTask.FromResult(ReferenceEquals(principal, _user));
        }
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
            => _now;
    }
}
