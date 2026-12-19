using System.Net;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// A UCP request signs in before the store reads the profile its <c>UCP-Agent</c> header names, so a request without
/// credentials, from a platform the store doesn't sell to, or naming another platform's profile never makes the store
/// fetch an address of the caller's choosing. A profile that can't be read is remembered for a short time.
/// </summary>
public sealed class UcpRequestFilterTests
{
    private const string AttackerProfile = "https://attacker.example/profile.json";

    private readonly Mock<IAgentPlatformStore> _platforms = new();
    private readonly CountingHandler _http = new();

    [Fact]
    public async Task ARequestWithoutCredentials_IsUnauthorized_WithoutFetchingTheProfileItNames()
    {
        // Arrange
        var httpContext = Request();

        // Act
        var result = await InvokeAsync(httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status401Unauthorized, StatusCode(result));
        Assert.Equal(0, _http.Calls);
    }

    [Fact]
    public async Task ASignedRequestFromAPlatformThatMayNotBuy_IsForbidden_WithoutFetchingTheProfile()
    {
        // Arrange
        _platforms
            .Setup(store => store.FindByProfileUrlAsync(AttackerProfile, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentPlatform { ItemId = "platform-1", Enabled = false, Protocols = [AgenticCommerceConstants.Protocols.Ucp], ProfileUrl = AttackerProfile });

        var httpContext = Request();
        httpContext.Request.Headers["Signature-Input"] = """sig1=("@method");keyid="k1";alg="ES256";created=1""";
        httpContext.Request.Headers["Signature"] = "sig1=:AAAA:";

        // Act
        var result = await InvokeAsync(httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status403Forbidden, StatusCode(result));
        Assert.Equal(0, _http.Calls);
    }

    [Fact]
    public async Task APlatformNamingAnotherProfile_IsForbidden_WithoutFetchingIt()
    {
        // Arrange
        _platforms
            .Setup(store => store.FindByApiKeyHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentPlatform { ItemId = "platform-1", Protocols = [AgenticCommerceConstants.Protocols.Ucp], ProfileUrl = "https://agents.example/profile.json" });

        var httpContext = Request();
        httpContext.Request.Headers["X-API-Key"] = "agk_test";

        // Act
        var result = await InvokeAsync(httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status403Forbidden, StatusCode(result));
        Assert.Equal(0, _http.Calls);
    }

    [Fact]
    public async Task AProfileThatCantBeRead_IsRemembered_SoTheNextRequestDoesNotFetchItAgain()
    {
        // Arrange
        var client = ProfileClient();

        // Act
        var first = await client.GetAsync(AttackerProfile, TestContext.Current.CancellationToken);
        var second = await client.GetAsync(AttackerProfile, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("profile_unreachable", first.Error);
        Assert.Equal("profile_unreachable", second.Error);
        Assert.Equal(1, _http.Calls);
    }

    [Fact]
    public async Task AProfileLargerThanTheLimit_WithoutALength_IsRefused()
    {
        // Arrange
        _http.Respond = () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new UnboundedStream()),
        };

        var client = ProfileClient();

        // Act
        var (profile, error) = await client.GetAsync(AttackerProfile, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(profile);
        Assert.Equal("profile_malformed", error);
    }

    private async Task<object> InvokeAsync(DefaultHttpContext httpContext)
    {
        var services = new ServiceCollection();

        services.AddSingleton(_platforms.Object);
        services.AddSingleton(new AgentPlatformAuthenticator(_platforms.Object, NullLogger<AgentPlatformAuthenticator>.Instance));
        services.AddSingleton(ProfileClient());

        httpContext.RequestServices = services.BuildServiceProvider();

        return await new UcpRequestFilter().InvokeAsync(new DefaultEndpointFilterInvocationContext(httpContext), _ => ValueTask.FromResult<object>(Results.Ok()));
    }

    private UcpProfileClient ProfileClient()
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(value => value.CreateClient(UcpProfileClient.HttpClientName)).Returns(() => new HttpClient(_http, disposeHandler: false));

        return new UcpProfileClient(factory.Object, new MemoryCache(Options.Create(new MemoryCacheOptions())), NullLogger<UcpProfileClient>.Instance);
    }

    private static DefaultHttpContext Request()
    {
        var httpContext = new DefaultHttpContext();
        var body = "{}"u8.ToArray();

        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("store.example");
        httpContext.Request.Path = "/ucp/v1/checkout-sessions";
        httpContext.Request.Body = new MemoryStream(body);
        httpContext.Request.ContentLength = body.Length;
        httpContext.Request.Headers[UcpConstants.AgentHeader] = $"""profile="{AttackerProfile}" """.Trim();

        return httpContext;
    }

    private static int? StatusCode(object result)
        => Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode;

    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        public Func<HttpResponseMessage> Respond { get; set; } = () => new HttpResponseMessage(HttpStatusCode.NotFound);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;

            return Task.FromResult(Respond());
        }
    }

    // A body that never ends, as a host that streams without a length would send.
    private sealed class UnboundedStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => 0; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Fill(buffer, (byte)' ', offset, count);

            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
            => throw new NotSupportedException();

        public override void SetLength(long value)
            => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
            => throw new NotSupportedException();
    }
}
