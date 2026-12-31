using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Core.Throttling;

/// <summary>
/// The one place a request's address becomes a throttling key. An IPv6 client is keyed by its /64, because a client
/// rotates addresses inside it and would otherwise never repeat a key. The address comes from Orchard Core's rate-limit
/// helpers, so a site behind a proxy must enable Orchard's Reverse Proxy feature for it to be the client's.
/// </summary>
public static class ClientNetworkKey
{
    /// <summary>
    /// The key of a request whose address is unknown.
    /// </summary>
    public const string Unknown = "unknown";

    /// <summary>
    /// The platform id every agent platform the store doesn't know (an unregistered UCP platform) counts under for the
    /// platform-wide limits: an origin costs such a caller nothing, so they share one budget.
    /// </summary>
    public const string UnregisteredAgentPlatformsId = "ucp-";

    private const string AgentPlatformPrefix = "agent-platform:";

    private const string AgentBuyerSeparator = "#buyer:";

    private const string CheckoutPrefix = "checkout:";

    private const string SharedNetworkPrefix = "shared-network:";

    private const string SharedNetworkShopperSeparator = "#shopper:";

    /// <summary>
    /// The key of an agent platform's requests, for limits where the request names no client of its own: every buyer an
    /// agent platform brings comes from the platform's servers, or (over MCP or A2A) from no known address at all. Keyed
    /// by the platform, one platform's misuse never locks out another.
    /// </summary>
    /// <param name="platformId">The agent platform's id.</param>
    public static string ForAgentPlatform(string platformId)
        => string.IsNullOrWhiteSpace(platformId) ? Unknown : AgentPlatformPrefix + platformId;

    /// <summary>
    /// The key of one buyer an agent platform brings: the platform plus something that names the buyer, such as the agent
    /// checkout. Limits tuned for one client network (wrong discount codes, declined cards) count per buyer with it, so
    /// one buyer's declines don't stop every buyer of a busy platform; <see cref="GetAgentPlatform(string)"/> gives the
    /// platform's own key back for the much higher limits the platform as a whole has.
    /// </summary>
    /// <param name="platformId">The agent platform's id.</param>
    /// <param name="buyerKey">What names the buyer, or <see langword="null"/> for the platform's key.</param>
    public static string ForAgentBuyer(string platformId, string buyerKey)
        => string.IsNullOrWhiteSpace(buyerKey) || string.IsNullOrWhiteSpace(platformId)
            ? ForAgentPlatform(platformId)
            : AgentPlatformPrefix + platformId + AgentBuyerSeparator + buyerKey;

    /// <summary>
    /// Whether a platform's key (<see cref="GetAgentPlatform(string)"/>) is the one every unregistered agent platform
    /// shares (<see cref="UnregisteredAgentPlatformsId"/>).
    /// </summary>
    /// <param name="platformKey">A platform's key.</param>
    public static bool IsUnregisteredAgentPlatforms(string platformKey)
        => string.Equals(platformKey, ForAgentPlatform(UnregisteredAgentPlatformsId), StringComparison.Ordinal);

    /// <summary>
    /// The platform's key of an agent buyer's key (<see cref="ForAgentBuyer(string, string)"/>), or <see langword="null"/>
    /// for any other key.
    /// </summary>
    /// <param name="key">A throttling key.</param>
    public static string GetAgentPlatform(string key)
    {
        if (string.IsNullOrEmpty(key) || !key.StartsWith(AgentPlatformPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var separator = key.LastIndexOf(AgentBuyerSeparator, StringComparison.Ordinal);

        return separator > AgentPlatformPrefix.Length ? key[..separator] : null;
    }

    /// <summary>
    /// The network of the request: the IPv4 address, or the IPv6 address masked to /64. Payment limits use this even for
    /// a signed-in buyer, because a card tester can register an account.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    public static string NetworkOnly(HttpContext httpContext)
    {
        if (httpContext is null)
        {
            return Unknown;
        }

        var raw = RateLimitPartitionHelpers.GetRemoteIpAddress(httpContext);

        return FromAddress(raw);
    }

    /// <summary>
    /// Whether the request's network key is one every buyer behind it shares: the connection's own address, which is the
    /// network key (<see cref="NetworkOnly(HttpContext)"/>), is loopback or private. That is a proxy or load balancer
    /// whose forwarded address no one applied, whether or not it adds <c>X-Forwarded-For</c> (an L4 load balancer or SNAT
    /// adds none), or a client on a private network. Behind a proxy that applied the forwarded address, the connection's
    /// address is the client's. It is decided from the connection alone, never from a header: a client that sent
    /// <c>X-Forwarded-For</c> itself could otherwise switch the per-network card-testing block off behind a load balancer
    /// that adds none, and a remote client can't make its own connection private.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    public static bool IsUnappliedPrivateProxy(HttpContext httpContext)
        => IsPrivateOrLoopback(httpContext?.Connection.RemoteIpAddress);

    /// <summary>
    /// The key a limit on what shoppers start (a checkout, a quote, a booking request) counts a request under, or
    /// <see langword="null"/> when nobody can be told apart: a guest behind a proxy whose forwarded address no one applied
    /// (<see cref="IsUnappliedPrivateProxy(HttpContext)"/>). Counted by that address, every shopper of the store would share
    /// one budget, and one visitor could stop its sales. A signed-in shopper behind such a proxy counts on their own.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="signedInByUser">Whether a signed-in shopper counts on their own whatever their network, as
    /// <see cref="From(HttpContext)"/> does.</param>
    public static string ForShopper(HttpContext httpContext, bool signedInByUser = false)
    {
        var isShared = IsUnappliedPrivateProxy(httpContext);

        if (isShared && httpContext.User?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        return isShared || signedInByUser ? From(httpContext) : NetworkOnly(httpContext);
    }

    /// <summary>
    /// The key of a limit nobody may go without, such as one on wrong codes. It is the network of a request, as
    /// <see cref="NetworkOnly(HttpContext)"/> gives it, unless every visitor may share that network: a loopback or private
    /// address (<see cref="IsUnappliedPrivateProxy(HttpContext)"/>), or none at all, as from a proxy that connects over a
    /// Unix socket. The key then names that network and, beside it, the shopper: a signed-in one by their account, and a
    /// guest by <paramref name="guestKey"/>. The shopper's own limit counts <see cref="GetShopper(string)"/>, and a second,
    /// much higher one counts <see cref="GetSharedNetwork(string)"/>, so a guest who gives no key, or a new one each time,
    /// is still counted. Use it with <see cref="AttemptLimiterShopperExtensions"/> and
    /// <see cref="ThrottlingServiceCollectionExtensions.AddShopperGroupRateLimit"/>.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="guestKey">What tells one guest from another there, such as <see cref="ForCheckoutId(string)"/>, or
    /// <see langword="null"/> when nothing does. It may come from the request: it only ever adds a limit.</param>
    /// <param name="signedInByUser">Whether a signed-in shopper counts by their account alone, whatever their network.</param>
    public static string ForShopperOrSharedNetwork(HttpContext httpContext, string guestKey = null, bool signedInByUser = false)
    {
        var network = NetworkOnly(httpContext);
        var user = From(httpContext);

        // Somebody who is signed in without an id can't be told apart by their account.
        user = string.Equals(user, network, StringComparison.Ordinal) ? null : user;

        if (signedInByUser && user is not null)
        {
            return user;
        }

        if (!AttemptLimiterShopperExtensions.IsSharedNetwork(httpContext))
        {
            return network;
        }

        var shopper = user ?? guestKey;

        return string.IsNullOrEmpty(shopper)
            ? SharedNetworkPrefix + network
            : SharedNetworkPrefix + network + SharedNetworkShopperSeparator + shopper;
    }

    /// <summary>
    /// The key of one checkout, for <see cref="ForShopperOrSharedNetwork(HttpContext, string, bool)"/>.
    /// </summary>
    /// <param name="checkoutId">The checkout, or <see langword="null"/> when there is none.</param>
    public static string ForCheckoutId(string checkoutId)
        => string.IsNullOrEmpty(checkoutId) ? null : CheckoutPrefix + checkoutId;

    /// <summary>
    /// The network every visitor may share that a key names (<see cref="ForShopperOrSharedNetwork(HttpContext, string, bool)"/>),
    /// or <see langword="null"/> for any other key.
    /// </summary>
    /// <param name="key">A throttling key.</param>
    public static string GetSharedNetwork(string key)
    {
        if (string.IsNullOrEmpty(key) || !key.StartsWith(SharedNetworkPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var separator = key.IndexOf(SharedNetworkShopperSeparator, StringComparison.Ordinal);

        return separator < 0 ? key[SharedNetworkPrefix.Length..] : key[SharedNetworkPrefix.Length..separator];
    }

    /// <summary>
    /// Who a key names for the limit of one shopper: the shopper on a network every visitor may share, or
    /// <see langword="null"/> when nothing tells them apart there. Any other key is given back unchanged.
    /// </summary>
    /// <param name="key">A throttling key.</param>
    public static string GetShopper(string key)
    {
        if (GetSharedNetwork(key) is null)
        {
            return key;
        }

        // A network never has the separator in it, so the first one ends the network, whatever the shopper's key holds.
        var separator = key.IndexOf(SharedNetworkShopperSeparator, StringComparison.Ordinal);

        return separator < 0 ? null : key[(separator + SharedNetworkShopperSeparator.Length)..];
    }

    /// <summary>
    /// The key a limit on paying for one checkout counts a request under: the network, or the checkout itself behind a
    /// proxy whose forwarded address no one applied (<see cref="IsUnappliedPrivateProxy(HttpContext)"/>), where every
    /// buyer shares the network.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="checkoutId">The checkout the request names.</param>
    public static string ForCheckout(HttpContext httpContext, string checkoutId)
        => IsUnappliedPrivateProxy(httpContext) ? CheckoutPrefix + checkoutId : NetworkOnly(httpContext);

    /// <summary>
    /// Whether an address is loopback or in a range no client on the internet has: IPv4 10/8, 172.16/12, 192.168/16, 127/8,
    /// 169.254/16 (link-local) and 100.64/10 (shared, which cloud load balancers use), IPv6 ::1, fc00::/7 and fe80::/10,
    /// and an IPv4 address mapped to IPv6 as its IPv4 address.
    /// </summary>
    /// <param name="address">The address.</param>
    public static bool IsPrivateOrLoopback(IPAddress address)
    {
        if (address is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        var bytes = address.GetAddressBytes();

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] == 10 ||
                bytes[0] == 127 ||
                (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                (bytes[0] == 192 && bytes[1] == 168) ||
                (bytes[0] == 169 && bytes[1] == 254) ||
                (bytes[0] == 100 && (bytes[1] & 0xC0) == 64);
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6 &&
            ((bytes[0] & 0xFE) == 0xFC || (bytes[0] == 0xFE && (bytes[1] & 0xC0) == 0x80));
    }

    /// <summary>
    /// The site the request comes from, for a daily allowance one holder must not multiply: the IPv4 address, or the IPv6
    /// address masked to /48, the block one site is usually given, since a holder of a /48 has 65,536 /64 networks.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    public static string Site(HttpContext httpContext)
        => SiteOf(NetworkOnly(httpContext));

    /// <summary>
    /// The site of a network key (<see cref="FromAddress(string)"/>): an IPv6 /64 widened to its /48. Any other key, such
    /// as an IPv4 address or an agent buyer's key, is given back unchanged.
    /// </summary>
    /// <param name="network">A network key.</param>
    public static string SiteOf(string network)
    {
        if (string.IsNullOrEmpty(network) || !network.EndsWith("/64", StringComparison.Ordinal) || !IPAddress.TryParse(network[..^3], out var ip))
        {
            return network;
        }

        var bytes = ip.GetAddressBytes();

        for (var i = 6; i < bytes.Length; i++)
        {
            bytes[i] = 0;
        }

        return new IPAddress(bytes) + "/48";
    }

    /// <summary>
    /// The client of the request: the signed-in user, otherwise the network.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    public static string From(HttpContext httpContext)
    {
        if (httpContext?.User?.Identity?.IsAuthenticated == true)
        {
            var key = RateLimitPartitionHelpers.GetClientPartitionKey(httpContext);

            if (!string.Equals(key, RateLimitPartitionHelpers.GetRemoteIpAddress(httpContext), StringComparison.Ordinal))
            {
                return key;
            }
        }

        return NetworkOnly(httpContext);
    }

    /// <summary>
    /// The network key of an address string. A key this class made already is given back unchanged, so a caller that
    /// is handed a key rather than an address can't turn every IPv6 network into <see cref="Unknown"/>.
    /// </summary>
    /// <param name="address">The address, or a network key.</param>
    public static string FromAddress(string address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return Unknown;
        }

        if ((address.StartsWith(AgentPlatformPrefix, StringComparison.Ordinal) && address.Length > AgentPlatformPrefix.Length) ||
            !string.IsNullOrEmpty(GetSharedNetwork(address)))
        {
            return address;
        }

        // An IPv6 key ends with its /64 prefix length, which IPAddress.TryParse refuses.
        if (address.EndsWith("/64", StringComparison.Ordinal))
        {
            address = address[..^3];

            if (!IPAddress.TryParse(address, out var network) || network.AddressFamily != AddressFamily.InterNetworkV6)
            {
                return Unknown;
            }
        }

        if (!IPAddress.TryParse(address, out var ip))
        {
            return Unknown;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (ip.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return ip.ToString();
        }

        var bytes = ip.GetAddressBytes();

        for (var i = 8; i < bytes.Length; i++)
        {
            bytes[i] = 0;
        }

        return new IPAddress(bytes) + "/64";
    }
}
