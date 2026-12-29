using System.Reflection;
using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Hubs;
using CrestApps.OrchardCore.AI.Chat.Interactions.Hubs;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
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
/// The hubs keep the user from when the page connected. Every turn and approval asks whether the sign-in still stands, and a
/// user whose account changed is told to sign in again instead of being answered.
/// </summary>
public sealed class AIChatHubSignInTests
{
    [Fact]
    public async Task AnInteraction_IsRefused_WhenTheAccountChanged_AndTheUserIsToldToSignInAgain()
    {
        // Arrange: the user holds every permission.
        var check = new SwitchableCheck();
        await using var services = Services(check);
        using var hub = new ChatInteractionHub(services, TimeProvider.System, NullLogger<ChatInteractionHub>.Instance, new PassThroughStringLocalizer<ChatInteractionHub>()) { Context = Connect() };

        // Act
        var before = await AuthorizeAsync(hub, services);
        check.IsCurrent = false;
        var after = await AuthorizeAsync(hub, services);

        // Assert
        Assert.True(before);
        Assert.False(after);
        Assert.Contains("Sign in again", (string)Call(hub, "GetNotAuthorizedMessage"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AChat_IsRefused_WhenTheAccountChanged_AndTheUserIsToldToSignInAgain()
    {
        // Arrange
        await using var services = Services(new SwitchableCheck { IsCurrent = false });
        var hub = new TestAIChatHub { Context = Connect() };

        // Act
        var allowed = await hub.AuthorizeAsync(services);

        // Assert
        Assert.False(allowed);
        Assert.Contains("Sign in again", hub.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public async Task ThePageOfASignedInPerson_DoesNotComeBackAsAVisitor(bool madeForAPerson, bool isSignedIn, bool isRefused)
    {
        // Arrange: the page's address, and who the site finds when the page connects.
        var person = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "Identity.Application"));
        var visitor = new ClaimsPrincipal(new ClaimsIdentity());
        var url = AIChatHub.GetUrl(new DefaultHttpContext { User = madeForAPerson ? person : visitor });
        var request = new DefaultHttpContext { User = isSignedIn ? person : visitor };
        request.Request.QueryString = new QueryString(url.Contains('?') ? url[url.IndexOf('?')..] : string.Empty);
        var hub = new TestAIChatHub { Context = Connect(request) };

        // Act
        var refusal = await Record.ExceptionAsync(hub.OnConnectedAsync);

        // Assert
        if (isRefused)
        {
            Assert.Contains("Sign in again", Assert.IsType<HubException>(refusal).Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Null(refusal);
        }
    }

    // Every method of the hub asks this first. The hub is sealed, and its methods run in a scope of the site.
    private static Task<bool> AuthorizeAsync(ChatInteractionHub hub, IServiceProvider services)
        => (Task<bool>)Call(hub, "AuthorizeAsync", services, new ChatInteraction { ItemId = "i1" });

    private static object Call(ChatInteractionHub hub, string method, params object[] arguments)
        => typeof(ChatInteractionHub).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Invoke(hub, arguments);

    private static ServiceProvider Services(IAIUserSignInCheck check)
        => new ServiceCollection()
            .AddLogging()
            .AddSingleton(check)
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, _) => true))
            .AddScoped<AIChatProfileAccessEvaluator>()
            .BuildServiceProvider();

    private static HubCallerContext Connect()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "Identity.Application"));

        return Connect(new DefaultHttpContext { User = user });
    }

    private static HubCallerContext Connect(HttpContext httpContext)
    {
        var features = new FeatureCollection();
        features.Set<IHttpContextFeature>(new ConnectionHttpContext { HttpContext = httpContext });
        var context = new Mock<HubCallerContext>();
        context.SetupGet(c => c.Features).Returns(features);
        context.SetupGet(c => c.User).Returns(httpContext.User);
        context.SetupGet(c => c.ConnectionAborted).Returns(CancellationToken.None);

        return context.Object;
    }

    private sealed class ConnectionHttpContext : IHttpContextFeature
    {
        public HttpContext HttpContext { get; set; }
    }

    private sealed class SwitchableCheck : IAIUserSignInCheck
    {
        public bool IsCurrent { get; set; } = true;

        public ValueTask<bool> IsCurrentAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(IsCurrent);
    }

    private sealed class TestAIChatHub : AIChatHub
    {
        public TestAIChatHub()
            : base(new ServiceCollection().BuildServiceProvider(), TimeProvider.System, NullLogger<AIChatHub>.Instance, new PassThroughStringLocalizer<AIChatHub>())
        {
        }

        public string Message => GetNotAuthorizedMessage();

        public Task<bool> AuthorizeAsync(IServiceProvider services)
            => AuthorizeProfileAsync(services, new AIProfile { ItemId = "p1", Name = "support" });
    }
}
