using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Services;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.TenantHierarchy;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.SiteLimits;

/// <summary>
/// The limits of one site, with a plan, a time zone, a clock and meters a test sets.
/// </summary>
internal sealed class SiteLimitsKit
{
    private static readonly Clock _realClock = new();

    private readonly ShellSettings _shellSettings = TestShellSettings.Child("site", TestShellSettings.Parent("firm"));
    private readonly MemoryDistributedCache _cache = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly SiteCalendar _calendar;
    private readonly IClock _clock;

    public SiteLimitsKit(ChildTenantPlan plan = null)
    {
        TenantHierarchySettingsWriter.WritePlan(_shellSettings, plan);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => UtcNow);
        clock.Setup(value => value.GetTimeZone(It.IsAny<string>())).Returns((string id) => _realClock.GetTimeZone(id));
        clock.Setup(value => value.ConvertToTimeZone(It.IsAny<DateTimeOffset>(), It.IsAny<ITimeZone>())).Returns((DateTimeOffset time, ITimeZone zone) => _realClock.ConvertToTimeZone(time, zone));
        _clock = clock.Object;

        var site = new Mock<ISiteService>();
        site.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(() => Mock.Of<ISite>(settings => settings.TimeZoneId == TimeZone));
        _calendar = new SiteCalendar(site.Object, _clock);
    }

    public string TimeZone { get; set; } = "UTC";

    public DateTime UtcNow { get; set; } = new(2027, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    public List<ISiteUsageMeter> Meters { get; } = [];

    public KeyedDistributedLock Lock { get; } = new();

    public SitePlanLimits Limits
        => new(_shellSettings, _calendar);

    /// <summary>
    /// Creates the service as one request gets it.
    /// </summary>
    public SiteLimitService CreateService()
        => new(Limits, new SiteLimitHolds(_cache, _clock, _shellSettings), Meters, Lock, NullLogger<SiteLimitService>.Instance);
}
