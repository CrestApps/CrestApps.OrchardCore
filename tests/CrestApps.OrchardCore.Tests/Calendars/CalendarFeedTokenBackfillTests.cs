using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Core.Services;
using CrestApps.OrchardCore.Calendars.Core.Indexes;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Calendar = CrestApps.OrchardCore.Calendars.Models.Calendar;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Issue #1802: the calendars whose feed secret is from before secrets were hashed got their hash in a deferred task,
/// which read and saved every calendar at once: a restart or one calendar that failed lost the rest for good. The work is a
/// resumable step now.
/// </summary>
public sealed class CalendarFeedTokenBackfillTests
{
    private static readonly EphemeralDataProtectionProvider _protection = new();

    [Fact]
    public async Task ARunStoppedPartWay_GoesOnFromItsCursor()
    {
        // Arrange
        await using var harness = await CreateAsync(5);
        var document = new ResumableStepsDocument();
        document.Pending[CalendarFeedTokenBackfill.StepName] = new ResumableStepContext();

        // Act: the site stops after the first pass, and the first two calendars are put back as they were.
        var pending = await PassAsync(harness, document);
        var afterFirst = await UpgradedAsync(harness);

        await PutBackAsync(harness, "cal-1");

        while (await PassAsync(harness, document))
        {
        }

        // Assert: the next passes start after them.
        Assert.True(pending);
        Assert.Equal(["cal-1", "cal-2"], afterFirst);
        Assert.Equal(["cal-2", "cal-3", "cal-4", "cal-5"], await UpgradedAsync(harness));
    }

    [Fact]
    public async Task ASecondFullRun_ChangesNothing()
    {
        // Arrange
        await using var harness = await CreateAsync(3);
        await RunToEndAsync(harness);
        var before = await ResumableStepKit.SnapshotAsync(harness.Store, CalendarsConstants.CollectionName);

        // Act
        await RunToEndAsync(harness);

        // Assert
        Assert.Equal(["cal-1", "cal-2", "cal-3"], await UpgradedAsync(harness));
        Assert.Equal(before, await ResumableStepKit.SnapshotAsync(harness.Store, CalendarsConstants.CollectionName));
    }

    [Fact]
    public async Task ACalendarThatCannotBeRead_IsSkippedAndLogged()
    {
        // Arrange
        await using var harness = await CreateAsync(4);
        var logger = new RecordingLogger<CalendarFeedTokenBackfill>();
        await ResumableStepKit.CorruptAsync<CalendarIndex>(harness.Store, CalendarsConstants.CollectionName, "cal-2");

        // Act
        await RunToEndAsync(harness, logger);

        // Assert
        foreach (var itemId in new[] { "cal-1", "cal-3", "cal-4" })
        {
            Assert.Equal(SecretTokens.Hash(Secret(itemId)), (await ReadAsync(harness, itemId)).FeedTokenHash);
        }

        Assert.Contains("cal-2", Assert.Single(logger.At(LogLevel.Warning)), StringComparison.Ordinal);
    }

    /// <summary>
    /// The address a calendar gave out before the upgrade opens before the step reaches it, and shows the same after it.
    /// </summary>
    [Fact]
    public async Task AFeedAddress_OpensBeforeAndAfterTheStep()
    {
        // Arrange
        await using var harness = await CreateAsync(1);
        var secret = Secret("cal-1");

        // Act
        var before = await FindAsync(harness, secret);
        await RunToEndAsync(harness);
        var after = await FindAsync(harness, secret);

        // Assert
        Assert.Equal("cal-1", before?.ItemId);
        Assert.Equal("cal-1", after?.ItemId);
        Assert.Equal(secret, _protection.UnprotectSetting("CrestApps.Calendars.FeedToken", after.ProtectedFeedToken));
    }

    private static string Secret(string itemId)
        => $"legacy-plain-feed-secret-0123456789-{itemId}";

    private static async Task<CalendarTestHarness> CreateAsync(int calendars)
    {
        var harness = await CalendarTestHarness.CreateAsync();

        for (var number = 1; number <= calendars; number++)
        {
            var itemId = $"cal-{number}";

            await harness.CreateCalendarAsync(CalendarTestHarness.General, $"Calendar {number}", calendar =>
            {
                calendar.ItemId = itemId;
                calendar.FeedToken = Secret(itemId);
            });
        }

        return harness;
    }

    private static CalendarFeedTokenBackfill Step(IServiceProvider services, ILogger<CalendarFeedTokenBackfill> logger = null)
        => new(services.GetRequiredService<global::YesSql.ISession>(), _protection, logger ?? services.GetRequiredService<ILogger<CalendarFeedTokenBackfill>>()) { BatchSize = 2 };

    private static Task<bool> PassAsync(CalendarTestHarness harness, ResumableStepsDocument document)
        => harness.RunAsync(services => ResumableStepKit.PassAsync(document, Step(services)));

    private static Task<int> RunToEndAsync(CalendarTestHarness harness, ILogger<CalendarFeedTokenBackfill> logger = null)
        => harness.RunAsync(services => ResumableStepKit.RunToEndAsync(Step(services, logger)));

    private static Task<Calendar> ReadAsync(CalendarTestHarness harness, string itemId)
        => harness.RunAsync(services => services.GetRequiredService<ICalendarStore>().FindByIdAsync(itemId).AsTask(), commit: false);

    private static Task<Calendar> FindAsync(CalendarTestHarness harness, string secret)
        => harness.RunAsync(services => services.GetRequiredService<ICalendarStore>().FindByFeedTokenAsync(secret), commit: false);

    private static Task PutBackAsync(CalendarTestHarness harness, string itemId)
        => harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<ICalendarStore>();
            var calendar = await store.FindByIdAsync(itemId);

            calendar.FeedTokenHash = null;
            calendar.ProtectedFeedToken = null;
            await store.UpdateAsync(calendar);
        });

    private static async Task<string[]> UpgradedAsync(CalendarTestHarness harness)
        => await harness.RunAsync(async services => (await services.GetRequiredService<ICalendarStore>().GetAllAsync())
            .Where(calendar => calendar.FeedTokenHash == SecretTokens.Hash(Secret(calendar.ItemId)) && !string.IsNullOrEmpty(calendar.ProtectedFeedToken))
            .Select(calendar => calendar.ItemId)
            .Order(StringComparer.Ordinal)
            .ToArray(), commit: false);
}
