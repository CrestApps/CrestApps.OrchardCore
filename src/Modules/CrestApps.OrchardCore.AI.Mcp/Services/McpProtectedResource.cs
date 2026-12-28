using System.Net;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Mcp.Models;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// The MCP server as an OAuth protected resource, as the MCP authorization spec asks in OpenID mode: its URL, the audience
/// a token must carry for it (RFC 8707), and where its protected resource metadata is published (RFC 9728).
/// </summary>
public static class McpProtectedResource
{
    /// <summary>
    /// The path of the MCP endpoint, under the tenant.
    /// </summary>
    public const string EndpointPath = "mcp";

    /// <summary>
    /// The path of the protected resource metadata of the MCP endpoint, under the tenant.
    /// </summary>
    public const string MetadataPath = ".well-known/oauth-protected-resource/" + EndpointPath;

    /// <summary>
    /// The claim that carries the audiences of an access token.
    /// </summary>
    public const string AudienceClaimType = "aud";

    /// <summary>
    /// The claim OpenIddict keeps the audiences in. A token in the Data Protection format, Orchard Core's default, has only
    /// this one.
    /// </summary>
    public const string OpenIddictAudienceClaimType = "oi_aud";

    /// <summary>
    /// The key of the request item set when a token was refused because it was issued for another resource.
    /// </summary>
    public const string InvalidAudienceItem = "CrestApps.Mcp.InvalidTokenAudience";

    /// <summary>
    /// Gets the base URL of the server that a token may name: the site's base URL (Settings → General) when it is set,
    /// otherwise the request's when its host is one of the allowed hosts (the MCP server's, and ASP.NET Core host
    /// filtering's unless it is <c>*</c>), or a loopback name on a request that comes from this machine. Without either, any
    /// host could be named, so there is none: a remote request naming <c>localhost</c> must not make a token issued for a
    /// developer's local server valid here.
    /// </summary>
    /// <param name="siteBaseUrl">The site's base URL.</param>
    /// <param name="settings">The MCP server settings.</param>
    /// <param name="request">The request.</param>
    /// <returns>The base URL with a trailing slash, or <see langword="null"/>.</returns>
    public static string GetTrustedBaseUrl(string siteBaseUrl, McpServerSettings settings, HttpRequest request)
    {
        if (!string.IsNullOrWhiteSpace(siteBaseUrl))
        {
            return siteBaseUrl.Trim().TrimEnd('/') + "/";
        }

        return request is not null && IsTrustedHost(request, settings)
            ? GetRequestBaseUrl(request)
            : null;
    }

    /// <summary>
    /// Gets the URL of the MCP endpoint, the resource a token must be issued for.
    /// </summary>
    /// <param name="siteBaseUrl">The site's base URL.</param>
    /// <param name="settings">The MCP server settings.</param>
    /// <param name="request">The request.</param>
    /// <returns>The URL, or <see langword="null"/> when it can't be trusted.</returns>
    public static string GetResourceUrl(string siteBaseUrl, McpServerSettings settings, HttpRequest request)
        => GetTrustedBaseUrl(siteBaseUrl, settings, request) is { } baseUrl ? baseUrl + EndpointPath : null;

    /// <summary>
    /// Gets the URL of the protected resource metadata, for the <c>WWW-Authenticate</c> header.
    /// </summary>
    /// <param name="siteBaseUrl">The site's base URL.</param>
    /// <param name="settings">The MCP server settings.</param>
    /// <param name="request">The request.</param>
    /// <returns>The URL, or <see langword="null"/> when the server's URL can't be trusted.</returns>
    public static string GetMetadataUrl(string siteBaseUrl, McpServerSettings settings, HttpRequest request)
        => GetTrustedBaseUrl(siteBaseUrl, settings, request) is { } baseUrl ? baseUrl + MetadataPath : null;

    /// <summary>
    /// Gets the audiences a token for this server may carry: the MCP endpoint's URL, and the token audience set on the
    /// settings, if any.
    /// </summary>
    /// <param name="siteBaseUrl">The site's base URL.</param>
    /// <param name="settings">The MCP server settings.</param>
    /// <param name="request">The request.</param>
    /// <returns>The audiences; empty when none can be trusted, so every token is refused.</returns>
    public static IReadOnlyList<string> GetAcceptedAudiences(string siteBaseUrl, McpServerSettings settings, HttpRequest request)
    {
        var audiences = new List<string>();

        if (GetResourceUrl(siteBaseUrl, settings, request) is { } resource)
        {
            audiences.Add(resource);
        }

        if (!string.IsNullOrWhiteSpace(settings?.OpenIdAudience))
        {
            audiences.Add(settings.OpenIdAudience.Trim());
        }

        return audiences;
    }

    /// <summary>
    /// Gets the authorization server clients get tokens from.
    /// </summary>
    /// <param name="siteBaseUrl">The site's base URL.</param>
    /// <param name="settings">The MCP server settings.</param>
    /// <param name="request">The request.</param>
    /// <returns>The URL, or <see langword="null"/> when it can't be trusted.</returns>
    public static string GetAuthorizationServer(string siteBaseUrl, McpServerSettings settings, HttpRequest request)
        => string.IsNullOrWhiteSpace(settings?.OpenIdAuthorizationServer)
            ? GetTrustedBaseUrl(siteBaseUrl, settings, request)
            : settings.OpenIdAuthorizationServer.Trim();

    /// <summary>
    /// Gets the scopes clients may ask for, from the settings.
    /// </summary>
    /// <param name="settings">The MCP server settings.</param>
    /// <returns>The scopes.</returns>
    public static string[] GetScopes(McpServerSettings settings)
        => [.. (settings?.OpenIdScopes ?? []).Where(scope => !string.IsNullOrWhiteSpace(scope)).Select(scope => scope.Trim()).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Determines whether a token carries one of the audiences.
    /// </summary>
    /// <param name="principal">The principal of the token.</param>
    /// <param name="audiences">The accepted audiences.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool HasAudience(ClaimsPrincipal principal, IEnumerable<string> audiences)
        => audiences?.Any(audience => HasAudience(principal, audience)) == true;

    /// <summary>
    /// Determines whether a token carries an audience.
    /// </summary>
    /// <param name="principal">The principal of the token.</param>
    /// <param name="audience">The audience.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool HasAudience(ClaimsPrincipal principal, string audience)
    {
        if (principal is null || string.IsNullOrWhiteSpace(audience))
        {
            return false;
        }

        var expected = audience.Trim().TrimEnd('/');

        return principal.FindAll(AudienceClaimType)
            .Concat(principal.FindAll(OpenIddictAudienceClaimType))
            .Any(claim => string.Equals(claim.Value?.Trim().TrimEnd('/'), expected, StringComparison.Ordinal));
    }

    /// <summary>
    /// Gets the <c>WWW-Authenticate</c> value for a token issued for another resource (RFC 6750 <c>invalid_token</c>).
    /// </summary>
    /// <param name="metadataUrl">The URL of the protected resource metadata.</param>
    /// <returns>The header value.</returns>
    public static string GetInvalidTokenChallenge(string metadataUrl)
        => "Bearer error=\"invalid_token\", error_description=\"The access token was not issued for this MCP server.\"" +
            (string.IsNullOrEmpty(metadataUrl) ? string.Empty : $", resource_metadata=\"{metadataUrl}\"");

    /// <summary>
    /// Builds the <c>WWW-Authenticate</c> value of a refused request: the scheme's own value with the
    /// <c>resource_metadata</c> parameter added.
    /// </summary>
    /// <param name="current">The value the authentication scheme wrote, if any.</param>
    /// <param name="metadataUrl">The URL of the protected resource metadata.</param>
    /// <returns>The value.</returns>
    public static string AddResourceMetadata(string current, string metadataUrl)
    {
        var parameter = $"resource_metadata=\"{metadataUrl}\"";

        if (string.IsNullOrWhiteSpace(current))
        {
            return "Bearer " + parameter;
        }

        if (current.Contains("resource_metadata=", StringComparison.OrdinalIgnoreCase))
        {
            return current;
        }

        var trimmed = current.Trim();

        return string.Equals(trimmed, "Bearer", StringComparison.OrdinalIgnoreCase)
            ? "Bearer " + parameter
            : trimmed + ", " + parameter;
    }

    /// <summary>
    /// Whether an entry of the allowed hosts can match a request's host: a host name, a name with a leading <c>*.</c>, an
    /// IP address (an IPv6 one in brackets), or <c>*</c>. The port of a request is not compared, so an entry with a
    /// scheme, a port or a path matches nothing.
    /// </summary>
    /// <param name="value">The entry.</param>
    /// <returns><see langword="true"/> when the entry can match.</returns>
    public static bool IsHostPattern(string value)
    {
        var host = value?.Trim();

        if (string.IsNullOrEmpty(host))
        {
            return false;
        }

        if (host == "*")
        {
            return true;
        }

        if (host.StartsWith("*.", StringComparison.Ordinal))
        {
            host = host[2..];
        }

        return Uri.CheckHostName(host) switch
        {
            UriHostNameType.Dns or UriHostNameType.IPv4 => true,
            UriHostNameType.IPv6 => host.StartsWith('[') && host.EndsWith(']'),
            _ => false,
        };
    }

    private static bool IsTrustedHost(HttpRequest request, McpServerSettings settings)
    {
        var hostFiltering = request.HttpContext?.RequestServices?.GetService<IOptions<HostFilteringOptions>>()?.Value;
        var patterns = (settings?.AllowedHosts ?? []).Concat(hostFiltering?.AllowedHosts ?? [])
            .Where(host => !string.IsNullOrWhiteSpace(host) && host.Trim() != "*")
            .Select(host => new StringSegment(host.Trim()))
            .ToList();

        var host = request.Host.HasValue ? request.Host.Host : null;

        if (patterns.Count == 0 || string.IsNullOrEmpty(host))
        {
            return false;
        }

        if (IsLoopbackName(host))
        {
            // Anyone can send "Host: localhost"; only a request from this machine is really for the local server.
            var remote = request.HttpContext?.Connection?.RemoteIpAddress;

            return remote is not null && IPAddress.IsLoopback(remote);
        }

        return HostString.MatchesAny(new StringSegment(host), patterns);
    }

    private static bool IsLoopbackName(string host)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var address = host.StartsWith('[') && host.EndsWith(']') ? host[1..^1] : host;

        return IPAddress.TryParse(address, out var ip) && IPAddress.IsLoopback(ip);
    }

    private static string GetRequestBaseUrl(HttpRequest request)
    {
        var pathBase = request.PathBase.Value?.TrimEnd('/') ?? string.Empty;

        return $"{request.Scheme}://{request.Host.Value}{pathBase}/";
    }
}
