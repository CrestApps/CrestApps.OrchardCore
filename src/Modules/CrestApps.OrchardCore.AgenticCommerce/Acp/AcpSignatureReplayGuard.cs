using System.Security.Cryptography;
using CrestApps.OrchardCore.AgenticCommerce.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Distributed;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.AgenticCommerce.Acp;

/// <summary>
/// Binds each verified ACP request signature to the request it first came with: the operation (the MCP tool name, or the
/// REST endpoint's matching operation), the checkout session's id and the idempotency key.
/// </summary>
/// <remarks>
/// ACP signs only the canonical JSON of the body, so the operation, the checkout id and the timestamp aren't covered by
/// the signature, and a signed body could otherwise be sent again to another checkout, another operation or with a new
/// idempotency key. The store remembers every verified signature (by its <c>r</c> value, see
/// <see cref="AcpRequestSignature.TryGetSignatureId"/>, and the signed bytes) for the idempotency lifetime, and refuses it
/// with any other request. The same request sent again (a retry) is let through, and the idempotency key gives it the
/// first answer.
/// </remarks>
public sealed class AcpSignatureReplayGuard
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(10);

    private readonly IDistributedCache _cache;
    private readonly IDistributedLock _distributedLock;
    private readonly ShellSettings _shellSettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="AcpSignatureReplayGuard"/> class.
    /// </summary>
    /// <param name="cache">The distributed cache the signatures are kept in.</param>
    /// <param name="distributedLock">The lock that keeps two requests with one signature apart.</param>
    /// <param name="shellSettings">The tenant.</param>
    public AcpSignatureReplayGuard(IDistributedCache cache, IDistributedLock distributedLock, ShellSettings shellSettings)
    {
        _cache = cache;
        _distributedLock = distributedLock;
        _shellSettings = shellSettings;
    }

    /// <summary>
    /// Records a verified signature with the request it came with, or returns <see langword="false"/> when it already came
    /// with another request.
    /// </summary>
    /// <param name="platformId">The signed-in platform.</param>
    /// <param name="input">The signed bytes.</param>
    /// <param name="signature">The verified signature.</param>
    /// <param name="target">The request, from <see cref="GetTarget"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> TryUseAsync(string platformId, byte[] input, string signature, string target, CancellationToken cancellationToken = default)
    {
        AcpRequestSignature.TryGetSignatureId(signature, out var signatureId);

        var key = $"acp-signature|{_shellSettings?.Name}|{platformId}|{Convert.ToHexStringLower(SHA256.HashData(input ?? []))}|{signatureId}";
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(key, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return false;
        }

        await using (locker)
        {
            var first = await _cache.GetStringAsync(key, cancellationToken);

            if (first is not null)
            {
                return string.Equals(first, target, StringComparison.Ordinal);
            }

            await _cache.SetStringAsync(key, target, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = AcpEndpoints.Idempotency.Lifetime,
            }, cancellationToken);

            return true;
        }
    }

    /// <summary>
    /// Returns what a signature is bound to: the operation, the checkout session's id and the idempotency key.
    /// </summary>
    /// <param name="operation">The operation, named as the MCP tool is (such as <c>complete_checkout_session</c>).</param>
    /// <param name="checkoutId">The checkout session's id, or <see langword="null"/>.</param>
    /// <param name="idempotencyKey">The idempotency key, or <see langword="null"/>.</param>
    public static string GetTarget(string operation, string checkoutId, string idempotencyKey)
        => string.Join('\n', operation ?? string.Empty, checkoutId ?? string.Empty, idempotencyKey ?? string.Empty);

    /// <summary>
    /// Returns what a REST request's signature is bound to, with the operation named as the MCP binding's tool is, so a
    /// request signed once may be sent over either binding.
    /// </summary>
    /// <param name="httpContext">The HTTP context.</param>
    public static string GetTarget(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var request = httpContext.Request;
        var operation = httpContext.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName switch
        {
            AcpEndpoints.Names.Create => AcpMcpEndpoints.Tools.Create,
            AcpEndpoints.Names.Get => AcpMcpEndpoints.Tools.Get,
            AcpEndpoints.Names.Update => AcpMcpEndpoints.Tools.Update,
            AcpEndpoints.Names.Complete => AcpMcpEndpoints.Tools.Complete,
            AcpEndpoints.Names.Cancel => AcpMcpEndpoints.Tools.Cancel,
            _ => $"{request.Method} {request.PathBase}{request.Path}",
        };

        var checkoutId = request.RouteValues.TryGetValue("id", out var id) ? id?.ToString() : null;

        return GetTarget(operation, checkoutId, request.Headers[AcpEndpoints.Idempotency.KeyHeader].ToString());
    }
}
