using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Security;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// A UCP request signs in before the store reads the profile its <c>UCP-Agent</c> header names, so a request without
/// credentials, from a platform the store doesn't sell to, or naming another platform's profile never makes the store
/// fetch an address of the caller's choosing. Until a signature that signs the request in alone verifies, every refusal
/// is the same 401. A signature must cover what UCP requires, be current, and is accepted again only with its request.
/// </summary>
public sealed class UcpRequestFilterTests : IDisposable
{
    private const string AttackerProfile = "https://attacker.example/profile.json";

    private readonly Mock<IAgentPlatformStore> _platforms = new();
    private readonly CountingHandler _http = new();
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly AgentSignatureReplayGuard _guard = new(
        new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
        new LocalLock(NullLogger<LocalLock>.Instance),
        shellSettings: null);

    private readonly UcpProfileFetchLimiter _limiter = new();
    private bool _allowUnregistered;

    public void Dispose()
    {
        _key.Dispose();
        _limiter.Dispose();
    }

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
    public async Task ASignedRequestFromAPlatformThatMayNotBuy_IsTheSame401_WithoutFetchingTheProfile()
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
        Assert.Equal(StatusCodes.Status401Unauthorized, StatusCode(result));
        Assert.Equal(HttpSignatureErrorCodes.SignatureInvalid, ErrorCode(result));
        Assert.Equal(0, _http.Calls);
    }

    [Theory]
    [InlineData("https://ATTACKER.example/profile.json?x=1")]
    [InlineData("https://attacker.example/profile.json/")]
    [InlineData("https://attacker.example/Profile.json#frag")]
    public async Task AVariantOfARegisteredProfile_IsNotAnUnregisteredPlatform(string variant)
    {
        // Arrange: the store finds the registered platform for the variant; it may not buy here, and has an IP limit.
        _allowUnregistered = true;
        _platforms
            .Setup(store => store.FindByProfileUrlAsync(variant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentPlatform { ItemId = "platform-1", Enabled = false, Protocols = [AgenticCommerceConstants.Protocols.Ucp], ProfileUrl = AttackerProfile });

        var httpContext = Request(variant);
        httpContext.Request.Headers["Signature-Input"] = """sig1=("@method");keyid="k1";alg="ES256";created=1""";
        httpContext.Request.Headers["Signature"] = "sig1=:AAAA:";

        // Act
        var result = await InvokeAsync(httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status401Unauthorized, StatusCode(result));
        Assert.Equal(0, _http.Calls);
    }

    [Fact]
    public async Task AnUnknownPlatformsProfileThatCantBeRead_IsTheSame401()
    {
        // Arrange
        _allowUnregistered = true;

        var httpContext = Request();
        httpContext.Request.Headers["Signature-Input"] = """sig1=("@method");keyid="k1";alg="ES256";created=1""";
        httpContext.Request.Headers["Signature"] = "sig1=:AAAA:";

        // Act
        var result = await InvokeAsync(httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status401Unauthorized, StatusCode(result));
        Assert.Equal(HttpSignatureErrorCodes.SignatureInvalid, ErrorCode(result));
        Assert.Equal(1, _http.Calls);
    }

    [Fact]
    public async Task UnknownPlatformsFromOneAddress_MayMakeTheStoreFetchOnlyAFewProfilesAMinute()
    {
        // Arrange
        _allowUnregistered = true;
        var results = new List<object>();

        // Act
        for (var index = 0; index <= UcpProfileFetchLimiter.PermitsPerMinute; index++)
        {
            var httpContext = Request($"https://attacker.example/profile-{index}.json");
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.7");
            httpContext.Request.Headers["Signature-Input"] = """sig1=("@method");keyid="k1";alg="ES256";created=1""";
            httpContext.Request.Headers["Signature"] = "sig1=:AAAA:";
            results.Add(await InvokeAsync(httpContext));
        }

        // Assert
        Assert.Equal(UcpProfileFetchLimiter.PermitsPerMinute, _http.Calls);
        Assert.Equal(StatusCodes.Status429TooManyRequests, StatusCode(results[^1]));
    }

    [Fact]
    public async Task ASignatureThatDoesNotCoverThePath_IsRefused()
    {
        // Arrange
        var httpContext = SignedWithApiKey(["@method", "@authority", "ucp-agent", "content-digest", "content-type"], created: null);

        // Act
        var result = await InvokeAsync(httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status401Unauthorized, StatusCode(result));
        Assert.Equal(HttpSignatureErrorCodes.SignatureInvalid, ErrorCode(result));
    }

    [Fact]
    public async Task ASignatureWithoutTheBodysDigest_IsRefused()
    {
        // Arrange
        var httpContext = SignedWithApiKey(["@method", "@authority", "@path", "ucp-agent"], created: null);

        // Act
        var result = await InvokeAsync(httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status401Unauthorized, StatusCode(result));
        Assert.Equal(HttpSignatureErrorCodes.SignatureInvalid, ErrorCode(result));
    }

    [Fact]
    public async Task ASignatureCreatedAnHourAgo_IsRefused()
    {
        // Arrange
        var httpContext = SignedWithApiKey(RequiredComponents, created: DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeSeconds());

        // Act
        var result = await InvokeAsync(httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status401Unauthorized, StatusCode(result));
        Assert.Equal(HttpSignatureErrorCodes.SignatureExpired, ErrorCode(result));
    }

    [Fact]
    public async Task ASignatureThatCameWithAnotherRequest_IsRefused()
    {
        // Arrange: the same signature was recorded with another request.
        var httpContext = SignedWithApiKey(RequiredComponents, created: DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var verification = HttpMessageSignatures.Verify(
            UcpRequestFilter.ToSignatureMessage(httpContext.Request),
            httpContext.Request.Headers["Signature-Input"].ToString(),
            httpContext.Request.Headers["Signature"].ToString(),
            _ => EcJsonWebKey.FromECDsa(_key, "k1", includePrivateKey: false));

        Assert.True(verification.Succeeded, verification.ErrorMessage);
        await _guard.TryUseAsync(UcpRequestFilter.GetSignatureKey("platform-1", verification), "another request", UcpRequestFilter.SignatureLifetime, TestContext.Current.CancellationToken);

        // Act
        var result = await InvokeAsync(httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status401Unauthorized, StatusCode(result));
        Assert.Equal(HttpSignatureErrorCodes.SignatureInvalid, ErrorCode(result));
    }

    [Fact]
    public async Task AProfileThatThrowsWhileItIsRead_IsUnreachable_AndRemembered()
    {
        // Arrange
        _http.Respond = () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new ThrowingStream()),
        };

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
    public void Canonicalize_KeepsThePathAndQuery_AndDropsCaseOfTheHostPortAndFragment()
    {
        // Act and Assert
        Assert.Equal("https://agents.example/Profile.json?v=1", AgentProfileUrls.Canonicalize("HTTPS://Agents.Example:443/Profile.json?v=1#top"));
        Assert.True(AgentProfileUrls.AreSame("https://AGENTS.example/p", "https://agents.example:443/p#x"));
        Assert.False(AgentProfileUrls.AreSame("https://agents.example/p", "https://agents.example/p?x=1"));
        Assert.Null(AgentProfileUrls.Canonicalize("ftp://agents.example/p"));
    }

    [Fact]
    public void FindMatch_FindsTheRegisteredPlatformForAVariant()
    {
        // Arrange
        var registered = new AgentPlatform { ItemId = "platform-1", ProfileUrl = "https://agents.example/profile.json" };
        var other = new AgentPlatform { ItemId = "platform-2", ProfileUrl = "https://other.example/profile.json" };

        // Act and Assert
        Assert.Same(registered, AgentProfileUrls.FindMatch([other, registered], "https://AGENTS.example/profile.json?x=1#y"));
        Assert.Same(registered, AgentProfileUrls.FindMatch([other, registered], "https://agents.example/Profile.json/"));
        Assert.Null(AgentProfileUrls.FindMatch([other, registered], "https://agents.example/elsewhere.json"));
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

        var site = new SiteSettings();
        site.Put(new AgenticCommerceSettings { AllowUnregisteredUcpPlatforms = _allowUnregistered });

        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(() => DateTime.UtcNow);

        services.AddSingleton(_platforms.Object);
        services.AddSingleton(siteService.Object);
        services.AddSingleton(clock.Object);
        services.AddSingleton(new AgentPlatformAuthenticator(_platforms.Object, NullLogger<AgentPlatformAuthenticator>.Instance));
        services.AddSingleton(ProfileClient());
        services.AddSingleton(_guard);
        services.AddSingleton(_limiter);

        httpContext.RequestServices = services.BuildServiceProvider();

        return await new UcpRequestFilter().InvokeAsync(new DefaultEndpointFilterInvocationContext(httpContext), _ => ValueTask.FromResult<object>(Results.Ok()));
    }

    private UcpProfileClient ProfileClient()
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(value => value.CreateClient(UcpProfileClient.HttpClientName)).Returns(() => new HttpClient(_http, disposeHandler: false));

        return new UcpProfileClient(factory.Object, new MemoryCache(Options.Create(new MemoryCacheOptions())), NullLogger<UcpProfileClient>.Instance);
    }

    private static readonly string[] RequiredComponents = ["@method", "@authority", "@path", "ucp-agent", "content-digest", "content-type"];

    // A request signed with the store's test key, from a platform that signs in with an API key and whose profile has the
    // key.
    private DefaultHttpContext SignedWithApiKey(IReadOnlyList<string> components, long? created)
    {
        _platforms
            .Setup(store => store.FindByApiKeyHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentPlatform { ItemId = "platform-1", Protocols = [AgenticCommerceConstants.Protocols.Ucp], ProfileUrl = AttackerProfile });

        _http.Respond = () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(new JsonObject
            {
                ["ucp"] = new JsonObject(),
                ["keys"] = new JsonArray(EcJsonWebKey.FromECDsa(_key, "k1", includePrivateKey: false).ToJson()),
            }.ToJsonString()),
        };

        var httpContext = Request();
        httpContext.Request.Headers["X-API-Key"] = "agk_test";

        var signature = HttpMessageSignatures.Sign(UcpRequestFilter.ToSignatureMessage(httpContext.Request), components, "k1", _key, created: created);

        httpContext.Request.Headers["Signature-Input"] = signature.SignatureInput;
        httpContext.Request.Headers["Signature"] = signature.Signature;

        return httpContext;
    }

    private static DefaultHttpContext Request(string profileUrl = AttackerProfile)
    {
        var httpContext = new DefaultHttpContext();
        var body = "{}"u8.ToArray();

        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("store.example");
        httpContext.Request.Path = "/ucp/v1/checkout-sessions";
        httpContext.Request.Body = new MemoryStream(body);
        httpContext.Request.ContentLength = body.Length;
        httpContext.Request.ContentType = "application/json";
        httpContext.Request.Headers["Content-Digest"] = ContentDigest.ComputeSha256(body);
        httpContext.Request.Headers[UcpConstants.AgentHeader] = $"""profile="{profileUrl}" """.Trim();

        return httpContext;
    }

    private static int? StatusCode(object result)
        => Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode;

    private static string ErrorCode(object result)
        => (Assert.IsAssignableFrom<IValueHttpResult>(result).Value as JsonObject)?["code"]?.GetValue<string>();

    // A body that fails part way through, as a connection that drops would.
    private sealed class ThrowingStream : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count)
            => throw new IOException("The connection dropped.");

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => throw new IOException("The connection dropped.");
    }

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
