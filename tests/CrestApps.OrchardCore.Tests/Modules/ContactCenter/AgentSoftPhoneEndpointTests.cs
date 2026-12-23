using System.Security.Claims;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Endpoints;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

public sealed class AgentSoftPhoneEndpointTests
{
    [Fact]
    public async Task SyncQueuedVoiceWork_WhenAuthorized_OffersQueuedVoiceWorkForCurrentUser()
    {
        var queuedVoiceWorkOfferService = new Mock<IQueuedVoiceWorkOfferService>();
        var httpContext = CreateHttpContext();

        var result = await AgentSoftPhoneEndpoints.HandleSyncQueuedVoiceWorkAsync(
            new TestAuthorizationService(true),
            CreateAntiforgery(),
            queuedVoiceWorkOfferService.Object,
            httpContext);

        Assert.Equal(StatusCodes.Status200OK, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        queuedVoiceWorkOfferService.Verify(
            service => service.OfferForUserAsync("user-1", httpContext.RequestAborted),
            Times.Once);
    }

    [Fact]
    public async Task SyncQueuedVoiceWork_WhenUnauthorized_ReturnsForbidden()
    {
        var queuedVoiceWorkOfferService = new Mock<IQueuedVoiceWorkOfferService>();

        var result = await AgentSoftPhoneEndpoints.HandleSyncQueuedVoiceWorkAsync(
            new TestAuthorizationService(false),
            CreateAntiforgery(),
            queuedVoiceWorkOfferService.Object,
            CreateHttpContext());

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(result).StatusCode);
        queuedVoiceWorkOfferService.Verify(
            service => service.OfferForUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CurrentIncomingOffer_WhenOfferExists_ReturnsOffer()
    {
        var offer = new PendingIncomingCallOffer();
        var pendingIncomingCallOfferService = new Mock<IPendingIncomingCallOfferService>();
        pendingIncomingCallOfferService
            .Setup(service => service.GetForUserAsync("user-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(offer);

        var result = await AgentSoftPhoneEndpoints.HandleCurrentIncomingOfferAsync(
            new TestAuthorizationService(true),
            [pendingIncomingCallOfferService.Object],
            CreateHttpContext());

        Assert.Equal(StatusCodes.Status200OK, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        Assert.Same(offer, Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
    }

    [Fact]
    public async Task CurrentIncomingOffer_WhenOfferMissing_ReturnsNotFound()
    {
        var pendingIncomingCallOfferService = new Mock<IPendingIncomingCallOfferService>();

        var result = await AgentSoftPhoneEndpoints.HandleCurrentIncomingOfferAsync(
            new TestAuthorizationService(true),
            [pendingIncomingCallOfferService.Object],
            CreateHttpContext());

        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }

    [Fact]
    public async Task RegistrationConfig_WhenBrowserProviderConfigured_ReturnsContributorConfig()
    {
        // Arrange
        var expected = new SoftPhoneRegistrationConfig
        {
            Provider = "Asterisk",
        };
        var provider = new Mock<ITelephonyProvider>();
        provider
            .As<ITelephonySoftPhoneCredentialsProvider>()
            .Setup(service => service.GetClientCredentialsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TelephonyClientCredentials
            {
                ProviderName = "Asterisk",
                AudioMode = TelephonyAudioMode.Browser,
                BrowserMediaAdapterName = "sipjs",
            });
        var resolver = new Mock<ITelephonyProviderResolver>();
        resolver.Setup(service => service.GetAsync(null)).ReturnsAsync(provider.Object);
        var contributor = new Mock<ISoftPhoneRegistrationConfigContributor>();
        contributor.SetupGet(service => service.ProviderName).Returns("Asterisk");
        contributor
            .Setup(service => service.BuildAsync(
                It.Is<SoftPhoneRegistrationConfigContext>(context =>
                    context.UserId == "user-1" &&
                    context.ProviderName == "Asterisk"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        // Act
        var result = await AgentSoftPhoneEndpoints.HandleRegistrationConfigAsync(
            new TestAuthorizationService(true),
            resolver.Object,
            [contributor.Object],
            CreateHttpContext());

        // Assert
        Assert.Equal(StatusCodes.Status200OK, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        Assert.Same(expected, Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
    }

    [Fact]
    public async Task RegistrationConfig_WhenAudioModeIsNotBrowser_ReturnsNotFound()
    {
        // Arrange
        var provider = new Mock<ITelephonyProvider>();
        provider
            .As<ITelephonySoftPhoneCredentialsProvider>()
            .Setup(service => service.GetClientCredentialsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TelephonyClientCredentials
            {
                ProviderName = "Asterisk",
                AudioMode = TelephonyAudioMode.None,
            });
        var resolver = new Mock<ITelephonyProviderResolver>();
        resolver.Setup(service => service.GetAsync(null)).ReturnsAsync(provider.Object);

        // Act
        var result = await AgentSoftPhoneEndpoints.HandleRegistrationConfigAsync(
            new TestAuthorizationService(true),
            resolver.Object,
            [],
            CreateHttpContext());

        // Assert
        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }

    private static IAntiforgery CreateAntiforgery()
    {
        var antiforgery = new Mock<IAntiforgery>();
        antiforgery
            .Setup(service => service.ValidateRequestAsync(It.IsAny<HttpContext>()))
            .Returns(Task.CompletedTask);

        return antiforgery.Object;
    }

    private static DefaultHttpContext CreateHttpContext()
    {
        return new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "user-1"),
            ], "Test")),
        };
    }

    // Regression: an agent whose browser tab had lost its sign-in kept a live connection, so they stayed Available, while
    // every registration their phone asked for was refused (403) without a word in the server log. The refusal now says
    // why, so the next occurrence is diagnosable from the log alone.
    [Fact]
    public async Task RegistrationConfig_WhenTheRequestIsNotSignedIn_IsRefusedAndLogged()
    {
        // Arrange
        var logs = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(logs));

        // Act
        var result = await AgentSoftPhoneEndpoints.HandleRegistrationConfigAsync(
            new TestAuthorizationService(false),
            Mock.Of<ITelephonyProviderResolver>(),
            [],
            new DefaultHttpContext(),
            loggerFactory);

        // Assert
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        var warning = Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains("not signed in", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RegistrationConfig_WhenTheProviderBuildsNoRegistration_IsRefusedAndLogged()
    {
        // Arrange
        var provider = new Mock<ITelephonyProvider>();
        provider
            .As<ITelephonySoftPhoneCredentialsProvider>()
            .Setup(service => service.GetClientCredentialsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TelephonyClientCredentials
            {
                ProviderName = "Telnyx",
                AudioMode = TelephonyAudioMode.Browser,
                BrowserMediaAdapterName = "telnyx-webrtc",
            });
        var resolver = new Mock<ITelephonyProviderResolver>();
        resolver.Setup(service => service.GetAsync(null)).ReturnsAsync(provider.Object);
        var contributor = new Mock<ISoftPhoneRegistrationConfigContributor>();
        contributor.SetupGet(service => service.ProviderName).Returns("Telnyx");
        var logs = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(logs));

        // Act
        var result = await AgentSoftPhoneEndpoints.HandleRegistrationConfigAsync(
            new TestAuthorizationService(true),
            resolver.Object,
            [contributor.Object],
            CreateHttpContext(),
            loggerFactory);

        // Assert
        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        var warning = Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains("'user-1'", warning.Message, StringComparison.Ordinal);
        Assert.Contains("could not build one", warning.Message, StringComparison.Ordinal);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName)
            => new CapturingLogger(Entries);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger : ILogger
        {
            private readonly List<(LogLevel Level, string Message)> _entries;

            public CapturingLogger(List<(LogLevel Level, string Message)> entries)
            {
                _entries = entries;
            }

            public IDisposable BeginScope<TState>(TState state)
                where TState : notnull
                => null;

            public bool IsEnabled(LogLevel logLevel)
                => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
                => _entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private sealed class TestAuthorizationService : IAuthorizationService
    {
        private readonly bool _isAuthorized;

        public TestAuthorizationService(bool isAuthorized)
        {
            _isAuthorized = isAuthorized;
        }

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object resource,
            IEnumerable<IAuthorizationRequirement> requirements)
        {
            return Task.FromResult(_isAuthorized
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());
        }

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object resource,
            string policyName)
        {
            return Task.FromResult(_isAuthorized
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());
        }
    }
}
