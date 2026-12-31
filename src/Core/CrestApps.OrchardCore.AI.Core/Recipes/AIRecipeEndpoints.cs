using System.Text.Json;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AI.Core.Recipes;

/// <summary>
/// The endpoints a recipe's AI connection or deployment would have the site call: every string property, at any depth,
/// whose name ends with <c>Endpoint</c> (a provider endpoint, an OAuth2 token endpoint), and for a tool instance also
/// <c>Url</c> (an HTTP API Request base URL, a documentation site, sitemap or index address). A recipe step checks them with
/// <see cref="IAIEndpointPolicy"/>, as the editor does, so a recipe cannot point a connection at the site's own network.
/// </summary>
public static class AIRecipeEndpoints
{
    /// <summary>
    /// Returns the first endpoint the policy refuses, or <see langword="null"/>.
    /// </summary>
    /// <param name="entry">The connection or deployment, as the recipe filled it in.</param>
    /// <param name="policy">The endpoint policy.</param>
    /// <param name="includeUrls">Whether properties whose name ends with <c>Url</c> are addresses too.</param>
    /// <param name="webSocketName">
    /// The property that may also hold a <c>wss://</c> or <c>ws://</c> address, for a provider that is called over a
    /// WebSocket, or <see langword="null"/>. The policy checks it as the <c>https://</c> or <c>http://</c> address of the
    /// same host.
    /// </param>
    public static string FindRefused(object entry, IAIEndpointPolicy policy, bool includeUrls = false, string webSocketName = null)
    {
        ArgumentNullException.ThrowIfNull(policy);

        if (entry is null)
        {
            return null;
        }

        return FirstRefused(JsonSerializer.SerializeToNode(entry, entry.GetType()), policy, includeUrls, webSocketName);
    }

    /// <summary>
    /// Returns the first endpoint in a recipe entry's JSON that the policy refuses, or <see langword="null"/>. An update
    /// is checked on what the recipe sends, before it is applied: the catalog saves an update as it applies it, so a check
    /// of the updated entry would come after the save.
    /// </summary>
    /// <param name="token">The recipe's JSON for the entry.</param>
    /// <param name="policy">The endpoint policy.</param>
    /// <param name="includeUrls">Whether properties whose name ends with <c>Url</c> are addresses too.</param>
    /// <param name="webSocketName">
    /// The property that may also hold a <c>wss://</c> or <c>ws://</c> address, for a provider that is called over a
    /// WebSocket, or <see langword="null"/>. The policy checks it as the <c>https://</c> or <c>http://</c> address of the
    /// same host.
    /// </param>
    public static string FindRefusedInRecipe(JsonObject token, IAIEndpointPolicy policy, bool includeUrls = false, string webSocketName = null)
    {
        ArgumentNullException.ThrowIfNull(policy);

        return token is null ? null : FirstRefused(token, policy, includeUrls, webSocketName);
    }

    private static string FirstRefused(JsonNode node, IAIEndpointPolicy policy, bool includeUrls, string webSocketName)
    {
        foreach (var (name, url) in Endpoints(node, includeUrls))
        {
            var address = string.Equals(name, webSocketName, StringComparison.OrdinalIgnoreCase) ? ToHttpAddress(url) : url;

            if (!policy.IsAllowed(address))
            {
                return url;
            }
        }

        return null;
    }

    // Only the scheme changes: the policy reads the host, the port and any user name from the text the recipe sent.
    private static string ToHttpAddress(string url)
    {
        var address = url.Trim();

        if (address.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
        {
            return string.Concat("https", address.AsSpan("wss".Length));
        }

        if (address.StartsWith("ws://", StringComparison.OrdinalIgnoreCase))
        {
            return string.Concat("http", address.AsSpan("ws".Length));
        }

        return url;
    }

    private static bool IsAddressName(string name, bool includeUrls)
        => name.EndsWith("Endpoint", StringComparison.OrdinalIgnoreCase) ||
            (includeUrls && name.EndsWith("Url", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<(string Name, string Url)> Endpoints(JsonNode node, bool includeUrls)
    {
        if (node is JsonObject obj)
        {
            foreach (var (name, value) in obj)
            {
                if (value is JsonValue leaf &&
                    IsAddressName(name, includeUrls) &&
                    leaf.TryGetValue<string>(out var url) &&
                    !string.IsNullOrWhiteSpace(url))
                {
                    yield return (name, url);
                }
                else
                {
                    foreach (var nested in Endpoints(value, includeUrls))
                    {
                        yield return nested;
                    }
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                foreach (var nested in Endpoints(item, includeUrls))
                {
                    yield return nested;
                }
            }
        }
    }
}
