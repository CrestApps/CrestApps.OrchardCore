using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Tests.Throttling;

/// <summary>
/// Requests as the site gets them from a visitor's address or from a proxy, and the limits a feature registers for them.
/// </summary>
internal static class LimitedRequests
{
    /// <summary>
    /// The address of a proxy on a private network whose forwarded address no one applied.
    /// </summary>
    public const string UnappliedProxy = "10.0.0.4";

    /// <summary>
    /// A second such proxy, or somebody else on a private network.
    /// </summary>
    public const string OtherPrivateAddress = "10.0.0.5";

    /// <summary>
    /// A proxy that connects over a Unix socket: the connection has no address.
    /// </summary>
    public const string SocketProxy = null;

    /// <summary>
    /// A visitor whose own address reaches the site.
    /// </summary>
    public const string PublicAddress = "203.0.113.7";

    /// <summary>
    /// Creates a request.
    /// </summary>
    /// <param name="address">The address of the connection, or <see langword="null"/> for none.</param>
    /// <param name="userName">Who is signed in, or <see langword="null"/> for a guest.</param>
    public static DefaultHttpContext Create(string address, string userName = null)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = address is null ? null : IPAddress.Parse(address);

        if (userName is not null)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userName), new Claim(ClaimTypes.Name, userName)], "Test"));
        }

        return httpContext;
    }

    /// <summary>
    /// Creates a limiter with the policies a feature registers.
    /// </summary>
    /// <param name="feature">The feature.</param>
    public static DistributedAttemptLimiter CreateLimiter(StartupBase feature)
    {
        var services = new ServiceCollection();
        feature.ConfigureServices(services);

        // Only the policies: what else a feature configures can need the whole site.
        using var provider = services.BuildServiceProvider();

        return CreateLimiter(provider.GetRequiredService<IOptions<AttemptLimitOptions>>());
    }

    /// <summary>
    /// Creates a limiter with some policies.
    /// </summary>
    /// <param name="options">The policies.</param>
    /// <param name="clock">The clock, or <see langword="null"/> for the real one.</param>
    public static DistributedAttemptLimiter CreateLimiter(IOptions<AttemptLimitOptions> options, IClock clock = null)
        => new(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            clock ?? new Clock(),
            options,
            NullLogger<DistributedAttemptLimiter>.Instance);

    /// <summary>
    /// Creates the request limiter of a group with every limit a feature registers for it, as Orchard Core chains them.
    /// </summary>
    /// <param name="feature">The feature.</param>
    /// <param name="groupName">The group.</param>
    public static PartitionedRateLimiter<HttpContext> CreateGroupLimiter(StartupBase feature, string groupName)
    {
        var services = new ServiceCollection();
        feature.ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var limits = provider.GetRequiredService<IOptions<RateLimitsOptions>>().Value.GroupRateLimits.Where(limit => limit.GroupName == groupName);

        return PartitionedRateLimiter.CreateChained([.. limits.Select(limit => PartitionedRateLimiter.Create<HttpContext, string>(limit.Partitioner))]);
    }

    /// <summary>
    /// Sends a request to a group's limiter and returns whether it goes ahead.
    /// </summary>
    /// <param name="limiter">The limiter.</param>
    /// <param name="httpContext">The request.</param>
    public static bool TrySend(this PartitionedRateLimiter<HttpContext> limiter, HttpContext httpContext)
    {
        using var lease = limiter.AttemptAcquire(httpContext);

        return lease.IsAcquired;
    }
}
