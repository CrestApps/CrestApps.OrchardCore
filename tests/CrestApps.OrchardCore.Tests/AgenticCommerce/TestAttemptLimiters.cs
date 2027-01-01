using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// Attempt limiters for agentic commerce tests: one that allows everything, and the real one over an in-memory cache.
/// </summary>
internal static class TestAttemptLimiters
{
    public static IAttemptLimiter Allowing()
    {
        var limiter = new Mock<IAttemptLimiter>();

        limiter.Setup(l => l.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(AttemptLimitResult.Unlimited);
        limiter.Setup(l => l.PeekAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(AttemptLimitResult.Unlimited);
        limiter.Setup(l => l.RecordFailureAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(AttemptLimitResult.Unlimited);

        return limiter.Object;
    }

    public static DistributedAttemptLimiter Create(AttemptLimitOptions options, IDistributedCache cache = null)
        => new(
            cache ?? new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            Mock.Of<IClock>(clock => clock.UtcNow == DateTime.UtcNow),
            Options.Create(options),
            NullLogger<DistributedAttemptLimiter>.Instance);
}
