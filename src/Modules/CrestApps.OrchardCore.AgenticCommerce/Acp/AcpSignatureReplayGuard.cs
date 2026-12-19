using System.Security.Cryptography;
using CrestApps.OrchardCore.AgenticCommerce.Core.Security;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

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
/// with any other request. Because the timestamp isn't signed, a window shorter than the idempotency lifetime would let a
/// replay through with a fresh timestamp, so the signature is kept as long as a retry could still be answered. The same
/// request sent again (a retry) is let through, and the idempotency key gives it the first answer. Reading a checkout
/// isn't bound: its body is empty, so a signer that signs deterministically (RFC 6979) sends the same signature for every
/// read.
/// </remarks>
public sealed class AcpSignatureReplayGuard
{
    private readonly AgentSignatureReplayGuard _guard;

    /// <summary>
    /// Initializes a new instance of the <see cref="AcpSignatureReplayGuard"/> class.
    /// </summary>
    /// <param name="guard">The store of verified signatures.</param>
    public AcpSignatureReplayGuard(AgentSignatureReplayGuard guard)
    {
        _guard = guard;
    }

    /// <summary>
    /// Records a verified signature with the request it came with, or tells that it already came with another request.
    /// </summary>
    /// <param name="platformId">The signed-in platform.</param>
    /// <param name="input">The signed bytes.</param>
    /// <param name="signature">The verified signature.</param>
    /// <param name="target">The request, from <see cref="GetTarget(string, string, string)"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<AgentSignatureUse> TryUseAsync(string platformId, byte[] input, string signature, string target, CancellationToken cancellationToken = default)
    {
        AcpRequestSignature.TryGetSignatureId(signature, out var signatureId);

        return _guard.TryUseAsync(
            $"acp|{platformId}|{Convert.ToHexStringLower(SHA256.HashData(input ?? []))}|{signatureId}",
            target,
            AcpEndpoints.Idempotency.Lifetime,
            cancellationToken);
    }

    /// <summary>
    /// Returns whether an operation's signatures are bound to their first request: every operation but reading a
    /// checkout.
    /// </summary>
    /// <param name="operation">The operation, named as the MCP tool is.</param>
    public static bool IsBound(string operation)
        => !string.Equals(operation, AcpMcpEndpoints.Tools.Get, StringComparison.Ordinal);

    /// <summary>
    /// Returns what a signature is bound to: the operation, the checkout session's id and the idempotency key.
    /// </summary>
    /// <param name="operation">The operation, named as the MCP tool is (such as <c>complete_checkout_session</c>).</param>
    /// <param name="checkoutId">The checkout session's id, or <see langword="null"/>.</param>
    /// <param name="idempotencyKey">The idempotency key, or <see langword="null"/>.</param>
    public static string GetTarget(string operation, string checkoutId, string idempotencyKey)
        => string.Join('\n', operation ?? string.Empty, checkoutId ?? string.Empty, idempotencyKey ?? string.Empty);

    /// <summary>
    /// Returns a REST request's operation, named as the MCP binding's tool is, so a request signed once may be sent over
    /// either binding.
    /// </summary>
    /// <param name="httpContext">The HTTP context.</param>
    public static string GetOperation(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var request = httpContext.Request;

        return httpContext.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName switch
        {
            AcpEndpoints.Names.Create => AcpMcpEndpoints.Tools.Create,
            AcpEndpoints.Names.Get => AcpMcpEndpoints.Tools.Get,
            AcpEndpoints.Names.Update => AcpMcpEndpoints.Tools.Update,
            AcpEndpoints.Names.Complete => AcpMcpEndpoints.Tools.Complete,
            AcpEndpoints.Names.Cancel => AcpMcpEndpoints.Tools.Cancel,
            _ => $"{request.Method} {request.PathBase}{request.Path}",
        };
    }

    /// <summary>
    /// Returns a REST request's checkout session id, from the route.
    /// </summary>
    /// <param name="httpContext">The HTTP context.</param>
    public static string GetCheckoutId(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        return httpContext.Request.RouteValues.TryGetValue("id", out var id) ? id?.ToString() : null;
    }
}
