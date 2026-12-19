using System.Security.Claims;
using CrestApps.OrchardCore.AI.Mcp.Models;
using Microsoft.AspNetCore.Http;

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
    /// Gets the URL of the MCP endpoint, such as <c>https://example.com/tenant/mcp</c>.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The URL.</returns>
    public static string GetResourceUrl(HttpRequest request)
        => GetBaseUrl(request) + EndpointPath;

    /// <summary>
    /// Gets the URL of the protected resource metadata of the MCP endpoint.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The URL.</returns>
    public static string GetMetadataUrl(HttpRequest request)
        => GetBaseUrl(request) + MetadataPath;

    /// <summary>
    /// Gets the audience a token must carry: the one the settings name, or the MCP endpoint's URL.
    /// </summary>
    /// <param name="settings">The MCP server settings.</param>
    /// <param name="request">The request.</param>
    /// <returns>The audience.</returns>
    public static string GetAudience(McpServerSettings settings, HttpRequest request)
        => string.IsNullOrWhiteSpace(settings?.OpenIdAudience)
            ? GetResourceUrl(request)
            : settings.OpenIdAudience.Trim();

    /// <summary>
    /// Gets the issuer that issues tokens for the MCP server: the one the settings name, or this site.
    /// </summary>
    /// <param name="settings">The MCP server settings.</param>
    /// <param name="request">The request.</param>
    /// <returns>The issuer.</returns>
    public static string GetAuthorizationServer(McpServerSettings settings, HttpRequest request)
        => string.IsNullOrWhiteSpace(settings?.OpenIdAuthorizationServer)
            ? GetBaseUrl(request)
            : settings.OpenIdAuthorizationServer.Trim();

    /// <summary>
    /// Determines whether a token's principal was issued for an audience. A trailing slash does not matter; anything
    /// else must match exactly, so a token issued for another API on the same authorization server is refused.
    /// </summary>
    /// <param name="principal">The principal of the token.</param>
    /// <param name="audience">The audience.</param>
    /// <returns><see langword="true"/> when the token carries the audience.</returns>
    public static bool HasAudience(ClaimsPrincipal principal, string audience)
    {
        if (principal is null || string.IsNullOrWhiteSpace(audience))
        {
            return false;
        }

        var expected = audience.Trim().TrimEnd('/');

        return principal.FindAll(AudienceClaimType)
            .Any(claim => string.Equals(claim.Value?.Trim().TrimEnd('/'), expected, StringComparison.Ordinal));
    }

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

    private static string GetBaseUrl(HttpRequest request)
    {
        var pathBase = request.PathBase.Value?.TrimEnd('/') ?? string.Empty;

        return $"{request.Scheme}://{request.Host.Value}{pathBase}/";
    }
}
