using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Security;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Endpoints;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AgenticCommerce.Ucp;

/// <summary>
/// Signs a UCP request in and agrees its version and capabilities, before the endpoint runs: it reads the body once,
/// finds the platform (API key, OAuth bearer token or an RFC 9421 signature with a key from the platform's profile),
/// and only then fetches the platform's profile named in <c>UCP-Agent</c> and checks the version. A request without
/// credentials, or from a platform the store doesn't sell to, never makes the store fetch a profile.
/// </summary>
public sealed class UcpRequestFilter : IEndpointFilter
{
    /// <summary>
    /// How long a verified signature is remembered with its request: as long as UCP keeps idempotency keys.
    /// </summary>
    internal static readonly TimeSpan SignatureLifetime = UcpEndpoints.Idempotency.Lifetime;

    /// <summary>
    /// How far a signature's <c>created</c> time may be from the store's clock.
    /// </summary>
    internal static readonly TimeSpan SignatureClockSkew = TimeSpan.FromMinutes(5);

    /// <inheritdoc />
    public async ValueTask<object> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var services = httpContext.RequestServices;
        var request = httpContext.Request;
        var body = await AgentRequestBody.ReadAsync(request);

        if (body is null)
        {
            return Fail(httpContext, body, StatusCodes.Status413PayloadTooLarge, "request_too_large", "The request is too large.");
        }

        string profileUrl = null;
        string requestedVersion = null;
        var agentHeader = request.Headers[UcpConstants.AgentHeader].ToString();

        if (!string.IsNullOrWhiteSpace(agentHeader))
        {
            if (!StructuredFieldParser.TryParseDictionary(agentHeader, out var agent) || agent.GetString("profile") is not { } profile)
            {
                return Fail(httpContext, body, StatusCodes.Status400BadRequest, "invalid_profile_url", "The UCP-Agent header doesn't name a profile.");
            }

            // The version is a member of its own, or a parameter of the profile (profile="..."; version="...").
            requestedVersion = agent.GetString("version")
                ?? (agent.TryGetValue("profile", out var profileMember) && profileMember.Item?.Parameters is { } parameters && parameters.TryGetValue("version", out var version) ? version as string : null);

            // A profile that isn't a web address (a placeholder such as "...") names nothing to read: the platform signs
            // in with its key, and the version it asks for is agreed with everything the store offers.
            profileUrl = Uri.TryCreate(profile, UriKind.Absolute, out var profileUri) && (profileUri.Scheme == Uri.UriSchemeHttps || profileUri.Scheme == Uri.UriSchemeHttp)
                ? profile
                : null;
        }

        var profiles = services.GetRequiredService<UcpProfileClient>();
        var signed = !string.IsNullOrEmpty(request.Headers["Signature-Input"]);

        // A body that doesn't match its digest is refused first: it needs no platform and no profile.
        if (signed && body.Length > 0 && !ContentDigest.Verify(request.Headers["Content-Digest"].ToString(), body))
        {
            return Fail(httpContext, body, StatusCodes.Status400BadRequest, "digest_mismatch", "The body doesn't match its Content-Digest.");
        }

        // The request signs in before any profile is read, so a request without credentials never makes the store fetch
        // an address it names.
        var authentication = await services.GetRequiredService<AgentPlatformAuthenticator>().AuthenticateAsync(httpContext, AgenticCommerceConstants.Protocols.Ucp);

        if (!authentication.Succeeded && authentication.Error is not null)
        {
            return Fail(httpContext, body, authentication.StatusCode, authentication.StatusCode == StatusCodes.Status401Unauthorized ? "unauthorized" : "forbidden", authentication.Error);
        }

        // When the signature alone signs the request in, every refusal until it verifies is the same 401, so a caller
        // can't learn which profiles are registered, which platforms may buy, or whether a profile could be read.
        var signatureOnly = false;
        var unregistered = false;

        if (!authentication.Succeeded)
        {
            if (!signed)
            {
                httpContext.Response.Headers.WWWAuthenticate = "Bearer";

                return Fail(httpContext, body, StatusCodes.Status401Unauthorized, "unauthorized", "Sign in with the platform's API key or OAuth token, or sign the request.");
            }

            if (profileUrl is null)
            {
                return Fail(httpContext, body, StatusCodes.Status401Unauthorized, "unauthorized", "A signed request names its platform's profile in the UCP-Agent header.");
            }

            signatureOnly = true;

            // The platform is found by the profile it names, and must be one the store sells to before its profile (and
            // the key in it) is read. A variant of a registered platform's address (another case, a query, a fragment) is
            // that platform's, never an unregistered platform without its limits.
            var platform = await services.GetRequiredService<IAgentPlatformStore>().FindByProfileUrlAsync(profileUrl, httpContext.RequestAborted);

            if (platform is not null && !AgentProfileUrls.AreSame(platform.ProfileUrl, profileUrl))
            {
                return Unverified(httpContext, body);
            }

            if (platform is null && (await services.GetRequiredService<ISiteService>().GetSettingsAsync<AgenticCommerceSettings>()).AllowUnregisteredUcpPlatforms)
            {
                var canonical = AgentProfileUrls.Canonicalize(profileUrl);

                platform = new AgentPlatform
                {
                    ItemId = UcpProfileClient.GetUnregisteredPlatformId(canonical),
                    Name = canonical,
                    Enabled = true,
                    Protocols = [AgenticCommerceConstants.Protocols.Ucp],
                    ProfileUrl = canonical,
                };

                unregistered = true;
            }

            if (platform is null)
            {
                return Unverified(httpContext, body);
            }

            authentication = AgentPlatformAuthenticator.Check(platform, AgenticCommerceConstants.Protocols.Ucp, httpContext);

            if (!authentication.Succeeded)
            {
                return Unverified(httpContext, body);
            }
        }

        var signedIn = authentication.Platform;

        // A platform acts only for its own profile, which is checked before the named profile is read.
        if (profileUrl is not null && !string.IsNullOrEmpty(signedIn.ProfileUrl) && !AgentProfileUrls.AreSame(profileUrl, signedIn.ProfileUrl))
        {
            return Fail(httpContext, body, StatusCodes.Status403Forbidden, "forbidden", "The UCP-Agent profile isn't the platform's.");
        }

        JsonObject platformProfile = null;

        if (profileUrl is not null)
        {
            // Each address can make the store fetch a profile once a minute at most; an unknown platform's request may also
            // make it fetch only a few new addresses a minute from one client address.
            if (unregistered &&
                !profiles.TryGetCached(profileUrl, out _, out _) &&
                !services.GetRequiredService<UcpProfileFetchLimiter>().TryAcquire(httpContext.Connection.RemoteIpAddress?.ToString()))
            {
                httpContext.Response.Headers.RetryAfter = "60";

                return Fail(httpContext, body, StatusCodes.Status429TooManyRequests, "rate_limited", "Too many requests from unknown platforms. Try again later.");
            }

            var (fetched, error) = await profiles.GetAsync(profileUrl, httpContext.RequestAborted);

            if (fetched is null)
            {
                if (signatureOnly)
                {
                    return Unverified(httpContext, body);
                }

                return Fail(
                    httpContext,
                    body,
                    error == "profile_unreachable" ? StatusCodes.Status424FailedDependency : error == "invalid_profile_url" ? StatusCodes.Status400BadRequest : StatusCodes.Status422UnprocessableEntity,
                    error,
                    "The platform's UCP profile can't be read.");
            }

            platformProfile = fetched;
        }
        else if (!string.IsNullOrEmpty(signedIn.ProfileUrl))
        {
            profileUrl = signedIn.ProfileUrl;
            platformProfile = (await profiles.GetAsync(profileUrl, httpContext.RequestAborted)).Profile;
        }

        if (signed)
        {
            var verified = await VerifyAsync(httpContext, body, signedIn, platformProfile, signatureOnly);

            if (verified is not null)
            {
                return verified;
            }
        }

        var negotiation = await services.GetRequiredService<UcpNegotiator>().NegotiateAsync(platformProfile, requestedVersion);

        if (negotiation.Version is null)
        {
            return Fail(httpContext, body, StatusCodes.Status422UnprocessableEntity, "version_unsupported", $"The store serves UCP {string.Join(" and ", UcpConstants.Versions)}.");
        }

        var linkedUserId = authentication.UserId;
        var scopes = authentication.Scopes ?? [];

        var agentRequest = new AgentRequest
        {
            Platform = signedIn,
            Scopes = scopes,
            LinkedUserId = linkedUserId,
            Body = body,
            Json = AgentRequestBody.Parse(body),
            Version = negotiation.Version,
            Capabilities = negotiation.Capabilities,
            PlatformProfile = platformProfile,
            ProfileUrl = profileUrl,
            Context = new AgentCheckoutContext
            {
                PlatformId = signedIn.ItemId,
                Protocol = AgenticCommerceConstants.Protocols.Ucp,
                ProtocolVersion = negotiation.Version,
                TestMode = signedIn.TestMode,
                AllowedPaymentHandlers = signedIn.AllowedPaymentHandlers ?? [],
                UserId = authentication.CheckoutUserId,
                ClientAddress = httpContext.Connection.RemoteIpAddress?.ToString(),
            },
        };

        agentRequest.Context.Properties[UcpProfileClient.ProfileUrlProperty] = profileUrl;
        agentRequest.Context.Properties[UcpProfileClient.WebhookUrlProperty] = UcpProfileClient.GetOrderWebhookUrl(platformProfile) ?? signedIn.WebhookUrl;
        agentRequest.Set(httpContext);
        httpContext.User = AgentPrincipal.Create(signedIn.ItemId);

        return await next(context);
    }

    // A signed request is checked against the key it names in the platform's profile (its digest was checked before). It
    // must cover what UCP's signatures specification says a request signature covers, a created or expires time must be
    // current, and the signature is accepted again only with the same request.
    private static async Task<IResult> VerifyAsync(HttpContext httpContext, byte[] body, AgentPlatform platform, JsonObject platformProfile, bool signatureOnly)
    {
        var request = httpContext.Request;
        var keys = JsonWebKeySet.Parse(platformProfile?["keys"]);
        var message = ToSignatureMessage(request);
        var now = httpContext.RequestServices.GetRequiredService<IClock>().UtcNow;
        var verification = HttpMessageSignatures.Verify(
            message,
            request.Headers["Signature-Input"].ToString(),
            request.Headers["Signature"].ToString(),
            keyId => keys.FirstOrDefault(key => string.Equals(key.Kid, keyId, StringComparison.Ordinal)),
            new HttpSignatureRequirements
            {
                RequiredComponents = HttpMessageSignatures.RequiredRequestComponents(message, body.Length > 0),
                Now = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)),
                MaxClockSkew = SignatureClockSkew,
            });

        if (!verification.Succeeded)
        {
            return signatureOnly
                ? Unverified(httpContext, body)
                : Fail(
                    httpContext,
                    body,
                    verification.ErrorCode == HttpSignatureErrorCodes.AlgorithmUnsupported ? StatusCodes.Status400BadRequest : StatusCodes.Status401Unauthorized,
                    verification.ErrorCode ?? HttpSignatureErrorCodes.SignatureInvalid,
                    "The request's signature can't be verified with the platform's keys.");
        }

        var use = await httpContext.RequestServices.GetRequiredService<AgentSignatureReplayGuard>().TryUseAsync(
            GetSignatureKey(platform.ItemId, verification),
            GetSignatureTarget(request),
            SignatureLifetime,
            httpContext.RequestAborted);

        return use switch
        {
            AgentSignatureUse.Accepted => null,
            AgentSignatureUse.Busy => Fail(httpContext, body, StatusCodes.Status409Conflict, "request_in_flight", "Another request with this signature is still being checked. Try again."),
            _ => Fail(httpContext, body, StatusCodes.Status401Unauthorized, HttpSignatureErrorCodes.SignatureInvalid, "The signature was already used with another request: sign each request."),
        };
    }

    /// <summary>
    /// Returns what identifies a verified signature: the platform, the key, and the <c>nonce</c> when the signer sent one,
    /// else the signature's <c>r</c> value (which the mirrored signature with <c>n - s</c> shares).
    /// </summary>
    /// <param name="platformId">The platform.</param>
    /// <param name="verification">The verified signature.</param>
    internal static string GetSignatureKey(string platformId, HttpSignatureVerification verification)
        => !string.IsNullOrEmpty(verification.Nonce)
            ? $"ucp|{platformId}|{verification.KeyId}|nonce:{verification.Nonce}"
            : $"ucp|{platformId}|{verification.KeyId}|r:{Convert.ToHexStringLower(verification.Signature.AsSpan(0, verification.Signature.Length / 2))}";

    /// <summary>
    /// Returns what a signature is bound to: the method, the path and query, the idempotency key and the body's digest.
    /// </summary>
    /// <param name="request">The request.</param>
    internal static string GetSignatureTarget(HttpRequest request)
        => string.Join(
            '\n',
            $"{request.Method} {request.PathBase}{request.Path}{request.QueryString}",
            request.Headers["Idempotency-Key"].ToString(),
            request.Headers["Content-Digest"].ToString());

    private static IResult Unverified(HttpContext httpContext, byte[] body)
        => Fail(httpContext, body, StatusCodes.Status401Unauthorized, HttpSignatureErrorCodes.SignatureInvalid, "The request's signature can't be verified.");

    // A JSON-RPC binding (UCP over A2A) answers the same errors as JSON-RPC errors, with the same HTTP status.
    private static IResult Fail(HttpContext httpContext, byte[] body, int statusCode, string code, string content)
        => httpContext.GetEndpoint()?.Metadata.GetMetadata<UcpJsonRpcErrors>() is not null
            ? UcpJsonRpc.WriteTransportError(body, statusCode, code, content)
            : UcpResults.Error(statusCode, code, content);

    internal static HttpSignatureMessage ToSignatureMessage(HttpRequest request)
    {
        var message = new HttpSignatureMessage
        {
            Method = request.Method,
            Scheme = request.Scheme,
            Authority = request.Host.Value?.ToLowerInvariant(),
            Path = $"{request.PathBase}{request.Path}",
            Query = request.QueryString.HasValue ? request.QueryString.Value : null,
        };

        foreach (var (name, values) in request.Headers)
        {
            message.Headers[name] = values.ToString();
        }

        return message;
    }
}
