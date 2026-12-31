using System.Globalization;
using System.Text.Json;
using System.Threading.RateLimiting;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Core.Throttling;

/// <summary>
/// Registers the attempt limiter and its policies, and adds group rate limits and 429 bodies to Orchard Core's Rate
/// Limits feature. Never write another attempt counter or 429 response: register a policy or a group limit.
/// </summary>
public static class ThrottlingServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IAttemptLimiter"/>. Safe to call more than once.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddAttemptLimiter(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<AttemptLimitOptions>();

        // Every tenant reads its overrides, whichever modules registered the policies.
        services.TryAddEnumerable(ServiceDescriptor.Transient<IPostConfigureOptions<AttemptLimitOptions>, AttemptPolicyConfiguration>());
        services.TryAddScoped<IAttemptLimiter, DistributedAttemptLimiter>();

        return services;
    }

    /// <summary>
    /// Registers an attempt policy with its defaults, overridable by configuration.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="name">The policy name.</param>
    /// <param name="permitLimit">How many attempts a key may have in a window.</param>
    /// <param name="window">The window.</param>
    /// <param name="blockDuration">How long a key that reached the limit stays blocked.</param>
    /// <param name="resetOnSuccess">Whether a success clears the counter.</param>
    public static IServiceCollection AddAttemptPolicy(this IServiceCollection services, string name, int permitLimit, TimeSpan window, TimeSpan blockDuration = default, bool resetOnSuccess = false)
    {
        services.AddAttemptLimiter();
        services.Configure<AttemptLimitOptions>(options => options.AddPolicy(name, permitLimit, window, blockDuration, resetOnSuccess));

        return services;
    }

    /// <summary>
    /// Registers the policy of a network every visitor may share, beside the policy of one shopper
    /// (<see cref="AttemptLimiterShopperExtensions"/>). Its limit ends with its window and has no longer block: that would
    /// hold back everybody there. So give it no longer a window than the shopper's policy holds one back for. Unless a tenant's
    /// configuration sets it, it is never stricter than the policy of one shopper: a store that raised or turned off that
    /// one, as it had to when everybody counted under it, keeps what it set.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="name">The policy name.</param>
    /// <param name="shopperPolicyName">The policy of one shopper.</param>
    /// <param name="permitLimit">How many attempts the network may have in a window.</param>
    /// <param name="window">The window.</param>
    /// <param name="countsFailures">Whether the two count failures, such as wrong codes, and not attempts.</param>
    public static IServiceCollection AddSharedNetworkAttemptPolicy(this IServiceCollection services, string name, string shopperPolicyName, int permitLimit, TimeSpan window, bool countsFailures = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(shopperPolicyName);

        services.AddAttemptPolicy(name, permitLimit, window);
        services.Configure<SharedNetworkPolicyOptions>(options => options.ShopperPolicies[name] = (shopperPolicyName, countsFailures));

        return services;
    }

    /// <summary>
    /// Applies the overrides in a configuration section (by policy name) after the code registrations. A tenant's own
    /// <c>CrestApps_Throttling:AttemptPolicies</c> section is applied by <see cref="AddAttemptLimiter"/> already; this is for
    /// another section.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The <c>CrestApps_Throttling:AttemptPolicies</c> section.</param>
    public static IServiceCollection AddAttemptPolicyOverrides(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);

        services.PostConfigure<AttemptLimitOptions>(options => AttemptPolicyConfiguration.Apply(section, options));

        return services;
    }

    /// <summary>
    /// Adds a built-in group limit, partitioned by <see cref="ClientNetworkKey"/>. It shows read-only under
    /// <b>Tools &gt; Rate Limits</b>. Call it only from a startup that requires the Rate Limits feature.
    /// </summary>
    /// <param name="options">The rate limit options.</param>
    /// <param name="groupName">The group the endpoints are tagged with.</param>
    /// <param name="permitLimit">How many requests a client may make in the window.</param>
    /// <param name="window">The window.</param>
    /// <param name="networkOnly">Whether to count by network even for a signed-in user.</param>
    public static RateLimitsOptions AddClientGroupRateLimit(this RateLimitsOptions options, string groupName, int permitLimit, TimeSpan window, bool networkOnly = false)
        => options.AddClientGroupRateLimit(groupName, permitLimit, window, networkOnly ? ClientNetworkKey.NetworkOnly : ClientNetworkKey.From);

    /// <summary>
    /// Adds a built-in group limit, partitioned by a key of the caller's own, such as
    /// <see cref="ClientNetworkKey.ForShopper(HttpContext, bool)"/>. It shows read-only under <b>Tools &gt; Rate Limits</b>.
    /// Call it only from a startup that requires the Rate Limits feature.
    /// </summary>
    /// <param name="options">The rate limit options.</param>
    /// <param name="groupName">The group the endpoints are tagged with.</param>
    /// <param name="permitLimit">How many requests a key may make in the window.</param>
    /// <param name="window">The window.</param>
    /// <param name="getKey">Gets the key a request counts under, or <see langword="null"/> when it isn't limited.</param>
    public static RateLimitsOptions AddClientGroupRateLimit(this RateLimitsOptions options, string groupName, int permitLimit, TimeSpan window, Func<HttpContext, string> getKey)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupName);
        ArgumentNullException.ThrowIfNull(getKey);

        if (options.HasGroupRateLimit(groupName))
        {
            return options;
        }

        var limited = RateLimitPartitionHelpers.CreateFixedWindowPolicy(groupName, permitLimit, window, getKey);

        options.AddGroupRateLimit(groupName, httpContext => getKey(httpContext) is null
            ? RateLimitPartition.GetNoLimiter(groupName + ":unlimited")
            : limited(httpContext));

        return options;
    }

    /// <summary>
    /// Adds a built-in group limit that counts by network, signed in or not, with a higher limit for a network that every
    /// visitor may share: a loopback or private address (<see cref="ClientNetworkKey.IsUnappliedPrivateProxy(HttpContext)"/>),
    /// or none at all, as from a proxy that connects over a Unix socket. It shows read-only under
    /// <b>Tools &gt; Rate Limits</b>. Call it only from a startup that requires the Rate Limits feature.
    /// </summary>
    /// <param name="options">The rate limit options.</param>
    /// <param name="groupName">The group the endpoints are tagged with.</param>
    /// <param name="permitLimit">How many requests a network may make in the window.</param>
    /// <param name="sharedNetworkPermitLimit">How many requests a network that every visitor may share may make in the window.</param>
    /// <param name="window">The window.</param>
    public static RateLimitsOptions AddNetworkGroupRateLimit(this RateLimitsOptions options, string groupName, int permitLimit, int sharedNetworkPermitLimit, TimeSpan window)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupName);

        if (options.HasGroupRateLimit(groupName))
        {
            return options;
        }

        // A network is always of one kind, so the two never share a partition.
        var limited = RateLimitPartitionHelpers.CreateFixedWindowPolicy(groupName, permitLimit, window, ClientNetworkKey.NetworkOnly);
        var sharedLimited = RateLimitPartitionHelpers.CreateFixedWindowPolicy(groupName, sharedNetworkPermitLimit, window, ClientNetworkKey.NetworkOnly);

        options.AddGroupRateLimit(groupName, httpContext => AttemptLimiterShopperExtensions.IsSharedNetwork(httpContext)
            ? sharedLimited(httpContext)
            : limited(httpContext));

        return options;
    }

    /// <summary>
    /// Adds a built-in group limit, partitioned by a key of the caller's own, with a higher limit for the visitors of a
    /// network everybody may share who can't be told apart
    /// (<see cref="ClientNetworkKey.ForShopperOrSharedNetwork(HttpContext, string, bool)"/> without a shopper): they count
    /// together. Don't tell them apart by what the request names, such as a checkout: nothing was looked up yet, so a made-up
    /// one would get a limit of its own. It shows read-only under <b>Tools &gt; Rate Limits</b>. Call it only from a startup
    /// that requires the Rate Limits feature.
    /// </summary>
    /// <param name="options">The rate limit options.</param>
    /// <param name="groupName">The group the endpoints are tagged with.</param>
    /// <param name="permitLimit">How many requests a key may make in the window.</param>
    /// <param name="sharedNetworkPermitLimit">How many requests a network that every visitor may share may make in the window.</param>
    /// <param name="window">The window.</param>
    /// <param name="getKey">Gets the key a request counts under.</param>
    public static RateLimitsOptions AddShopperGroupRateLimit(this RateLimitsOptions options, string groupName, int permitLimit, int sharedNetworkPermitLimit, TimeSpan window, Func<HttpContext, string> getKey)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupName);
        ArgumentNullException.ThrowIfNull(getKey);

        if (options.HasGroupRateLimit(groupName))
        {
            return options;
        }

        // A shared network's key is never one of the others, so the two never share a partition.
        var limited = RateLimitPartitionHelpers.CreateFixedWindowPolicy(groupName, permitLimit, window, getKey);
        var sharedLimited = RateLimitPartitionHelpers.CreateFixedWindowPolicy(groupName, sharedNetworkPermitLimit, window, getKey);

        options.AddGroupRateLimit(groupName, httpContext => ClientNetworkKey.GetShopper(getKey(httpContext)) is null
            ? sharedLimited(httpContext)
            : limited(httpContext));

        return options;
    }

    /// <summary>
    /// Answers a refused request on the named routes with one problem+json 429 body and a <c>Retry-After</c> header.
    /// </summary>
    /// <param name="options">The rate limit options.</param>
    /// <param name="routeNames">The routes.</param>
    public static RateLimitsOptions AddJsonRejectionHandler(this RateLimitsOptions options, params string[] routeNames)
    {
        ArgumentNullException.ThrowIfNull(options);

        foreach (var routeName in routeNames ?? [])
        {
            options.AddRouteRejectionHandler(routeName, WriteProblemAsync);
        }

        return options;
    }

    /// <summary>
    /// Marks a response as refused by a limit: the 429 status and a <c>Retry-After</c> header, with no body. For an endpoint
    /// that answers a person with a page of the site; <see cref="WriteTooManyRequestsAsync"/> answers a script or an API client.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="retryAfter">How long to wait.</param>
    /// <returns>The seconds to wait, as the header says them.</returns>
    public static int SetTooManyRequests(HttpContext httpContext, TimeSpan retryAfter)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));

        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        httpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        return seconds;
    }

    /// <summary>
    /// The minutes a page tells a person to wait when a limit refused them: whole, rounded up, and at least one.
    /// </summary>
    /// <param name="retryAfter">How long to wait.</param>
    public static int GetMinutesToWait(TimeSpan retryAfter)
        => Math.Max(1, (int)Math.Ceiling(retryAfter.TotalMinutes));

    /// <summary>
    /// Writes a 429 problem+json response with a <c>Retry-After</c> header.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="retryAfter">How long to wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static Task WriteTooManyRequestsAsync(HttpContext httpContext, TimeSpan retryAfter, CancellationToken cancellationToken = default)
        => WriteTooManyRequestsAsync(httpContext, retryAfter, "Too many attempts. Wait a moment, then try again.", cancellationToken);

    /// <summary>
    /// Writes a 429 problem+json response with a <c>Retry-After</c> header and a message of the caller's own, for a script
    /// that shows it to a person.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="retryAfter">How long to wait.</param>
    /// <param name="message">What happened and when to try again, in the person's language.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task WriteTooManyRequestsAsync(HttpContext httpContext, TimeSpan retryAfter, string message, CancellationToken cancellationToken = default)
    {
        var seconds = SetTooManyRequests(httpContext, retryAfter);

        httpContext.Response.ContentType = "application/problem+json";

        await httpContext.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            type = "https://tools.ietf.org/html/rfc6585#section-4",
            title = "Too many requests.",
            status = StatusCodes.Status429TooManyRequests,
            detail = message,

            // The storefront scripts (checkout-payment.js) show errorMessage; without it a buyer sees a generic failure.
            errorMessage = message,
            retryAfter = seconds,
        }), cancellationToken);
    }

    // Two modules may share a group, such as the provider webhooks; the first registration stands.
    private static bool HasGroupRateLimit(this RateLimitsOptions options, string groupName)
        => options.GroupRateLimits.Any(limit => string.Equals(limit.GroupName, groupName, StringComparison.OrdinalIgnoreCase));

    private static ValueTask WriteProblemAsync(Microsoft.AspNetCore.RateLimiting.OnRejectedContext context, CancellationToken cancellationToken)
    {
        var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var value) ? value : TimeSpan.FromSeconds(60);

        return new ValueTask(WriteTooManyRequestsAsync(context.HttpContext, retryAfter, cancellationToken));
    }
}
