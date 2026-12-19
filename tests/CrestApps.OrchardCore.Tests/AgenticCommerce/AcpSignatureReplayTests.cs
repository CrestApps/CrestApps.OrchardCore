using System.Buffers.Text;
using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Acp;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Security;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// ACP signs only the canonical JSON of the body, so the store binds each verified signature to the request it first came
/// with: the operation (the MCP tool, or the matching REST endpoint), the checkout session and the idempotency key. The
/// same signature with another request is refused, in any of its encodings; a retry of the same request and a new
/// signature over the same bytes are accepted.
/// </summary>
public sealed class AcpSignatureReplayTests : IDisposable
{
    private static readonly DateTime _now = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);

    private const string Timestamp = "2026-11-10T12:00:00Z";

    private const string Body = """{"payment_data":{"token":"spt_123","provider":"stripe"}}""";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ServiceProvider _services;
    private readonly AgentPlatform _platform;

    public AcpSignatureReplayTests()
    {
        _platform = new AgentPlatform
        {
            ItemId = "platform-1",
            Protocols = [AgenticCommerceConstants.Protocols.Acp],
            AcpRequireSignedRequests = true,
            AcpSignatureAlgorithm = AcpRequestSignature.ES256,
            AcpSignaturePublicKey = EcJsonWebKey.FromECDsa(_key, "agent-1", includePrivateKey: false).ToJson().ToJsonString(),
        };

        var platforms = new Mock<IAgentPlatformStore>();
        platforms
            .Setup(store => store.FindByApiKeyHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(_platform);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        var services = new ServiceCollection();

        services.AddSingleton(clock.Object);
        services.AddSingleton(new AgentPlatformAuthenticator(platforms.Object, NullLogger<AgentPlatformAuthenticator>.Instance));
        services.AddSingleton(new AcpSignatureReplayGuard(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            shellSettings: null));

        _services = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        _services.Dispose();
        _key.Dispose();
    }

    [Fact]
    public async Task Rest_ASignedRequestSentAgainForAnotherCheckout_IsRefused()
    {
        // Arrange
        var signature = Sign(Body);

        // Act
        var first = await InvokeRestAsync(AcpEndpoints.Names.Complete, "cs_A", "key-1", signature);
        var replayed = await InvokeRestAsync(AcpEndpoints.Names.Complete, "cs_B", "key-1", signature);

        // Assert
        Assert.Equal(StatusCodes.Status200OK, StatusCode(first));
        Assert.Equal(StatusCodes.Status401Unauthorized, StatusCode(replayed));
    }

    [Fact]
    public async Task Rest_TheSameRequestSentAgain_IsAccepted()
    {
        // Arrange
        var signature = Sign(Body);

        // Act
        var first = await InvokeRestAsync(AcpEndpoints.Names.Complete, "cs_A", "key-1", signature);
        var retry = await InvokeRestAsync(AcpEndpoints.Names.Complete, "cs_A", "key-1", signature);

        // Assert
        Assert.Equal(StatusCodes.Status200OK, StatusCode(first));
        Assert.Equal(StatusCodes.Status200OK, StatusCode(retry));
    }

    [Fact]
    public async Task Mcp_ASignedCallSentAgainForAnotherToolOrIdempotencyKey_IsRefused()
    {
        // Arrange
        var signature = Sign(Body);

        // Act
        var first = await CheckAsync(signature, AcpMcpEndpoints.Tools.Complete, "cs_A", "key-1");
        var otherTool = await CheckAsync(signature, AcpMcpEndpoints.Tools.Update, "cs_A", "key-1");
        var otherKey = await CheckAsync(signature, AcpMcpEndpoints.Tools.Complete, "cs_A", "key-2");

        // Assert
        Assert.Null(first);
        Assert.Equal(AcpSignatureCheck.ReplayedMessage, otherTool);
        Assert.Equal(AcpSignatureCheck.ReplayedMessage, otherKey);
    }

    [Fact]
    public async Task ARequestSignedOverRestThenSentOverMcp_IsTheSameRequest()
    {
        // Arrange
        var signature = Sign(Body);

        // Act
        var rest = await InvokeRestAsync(AcpEndpoints.Names.Complete, "cs_A", "key-1", signature);
        var mcp = await CheckAsync(signature, AcpMcpEndpoints.Tools.Complete, "cs_A", "key-1");

        // Assert
        Assert.Equal(StatusCodes.Status200OK, StatusCode(rest));
        Assert.Null(mcp);
    }

    [Fact]
    public async Task ANewSignatureOverTheSameBytes_ForAnotherCheckout_IsAccepted()
    {
        // Arrange: a cancel without a payload signs the same (empty) bytes for every checkout.
        var first = Sign(null);
        var second = Sign(null);

        // Act
        var cancelA = await CheckAsync(first, AcpMcpEndpoints.Tools.Cancel, "cs_A", "key-1", payload: null);
        var cancelB = await CheckAsync(second, AcpMcpEndpoints.Tools.Cancel, "cs_B", "key-2", payload: null);

        // Assert
        Assert.Null(cancelA);
        Assert.Null(cancelB);
    }

    [Fact]
    public async Task TheSameSignatureInAnotherEncoding_ForAnotherCheckout_IsRefused()
    {
        // Arrange
        var signature = Sign(Body);
        var der = ToDer(signature, mirror: false);
        var mirrored = ToDer(signature, mirror: true);

        // Act
        var first = await CheckAsync(signature, AcpMcpEndpoints.Tools.Complete, "cs_A", "key-1");
        var asDer = await CheckAsync(der, AcpMcpEndpoints.Tools.Complete, "cs_B", "key-1");
        var asMirror = await CheckAsync(mirrored, AcpMcpEndpoints.Tools.Complete, "cs_C", "key-1");

        // Assert
        Assert.Null(first);
        Assert.Equal(AcpSignatureCheck.ReplayedMessage, asDer);
        Assert.Equal(AcpSignatureCheck.ReplayedMessage, asMirror);
    }

    [Fact]
    public void TryGetSignatureId_IsTheSameForEveryEncodingOfOneSignature()
    {
        // Arrange
        var signature = Sign(Body);

        // Act
        Assert.True(AcpRequestSignature.TryGetSignatureId(signature, out var p1363));
        Assert.True(AcpRequestSignature.TryGetSignatureId(ToDer(signature, mirror: false), out var der));
        Assert.True(AcpRequestSignature.TryGetSignatureId(ToDer(signature, mirror: true), out var mirrored));
        Assert.True(AcpRequestSignature.TryGetSignatureId(Sign(Body), out var another));

        // Assert
        Assert.Equal(p1363, der);
        Assert.Equal(p1363, mirrored);
        Assert.NotEqual(p1363, another);
    }

    private async Task<object> InvokeRestAsync(string endpointName, string checkoutId, string idempotencyKey, string signature)
    {
        var body = Encoding.UTF8.GetBytes(Body);
        var httpContext = new DefaultHttpContext { RequestServices = _services };

        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.Path = $"/acp/checkout_sessions/{checkoutId}/complete";
        httpContext.Request.Body = new MemoryStream(body);
        httpContext.Request.ContentLength = body.Length;
        httpContext.Request.RouteValues["id"] = checkoutId;
        httpContext.Request.Headers[AcpConstants.VersionHeader] = AcpConstants.Versions[^1];
        httpContext.Request.Headers["X-API-Key"] = "agk_test";
        httpContext.Request.Headers[AcpEndpoints.Idempotency.KeyHeader] = idempotencyKey;
        httpContext.Request.Headers[AcpRequestSignature.SignatureHeader] = signature;
        httpContext.Request.Headers[AcpRequestSignature.TimestampHeader] = Timestamp;
        httpContext.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new EndpointNameMetadata(endpointName)), endpointName));

        return await new AcpRequestFilter().InvokeAsync(new DefaultEndpointFilterInvocationContext(httpContext), _ => ValueTask.FromResult<object>(Results.Ok()));
    }

    private Task<string> CheckAsync(string signature, string tool, string checkoutId, string idempotencyKey, string payload = Body)
    {
        var httpContext = new DefaultHttpContext { RequestServices = _services };

        return AcpSignatureCheck.CheckAsync(
            httpContext,
            _platform,
            AcpRequestSignature.GetSigningInput(payload is null ? null : JsonNode.Parse(payload)),
            signature,
            Timestamp,
            AcpSignatureReplayGuard.GetTarget(tool, checkoutId, idempotencyKey));
    }

    private string Sign(string body)
        => AcpRequestSignature.Sign(AcpRequestSignature.GetSigningInput(body is null ? null : JsonNode.Parse(body)), _key);

    // The same signature as DER, or with s replaced by n - s, which verifies too.
    private static string ToDer(string signature, bool mirror)
    {
        var bytes = Base64Url.DecodeFromChars(signature.TrimEnd('='));
        var r = new BigInteger(bytes.AsSpan(0, 32), isUnsigned: true, isBigEndian: true);
        var s = new BigInteger(bytes.AsSpan(32, 32), isUnsigned: true, isBigEndian: true);

        if (mirror)
        {
            var n = BigInteger.Parse("0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551", System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
            s = n - s;
        }

        var writer = new AsnWriter(AsnEncodingRules.DER);

        using (writer.PushSequence())
        {
            writer.WriteInteger(r);
            writer.WriteInteger(s);
        }

        return Base64Url.EncodeToString(writer.Encode());
    }

    private static int? StatusCode(object result)
        => result is IStatusCodeHttpResult status ? status.StatusCode : null;
}
