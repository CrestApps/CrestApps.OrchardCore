using CrestApps.OrchardCore.Calendars.Core.Indexes;
using CrestApps.OrchardCore.Calendars.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Calendars.Migrations;

internal sealed class CalendarMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public CalendarMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await CalendarIndexSchema.CreateAsync(SchemaBuilder);
        await CreateReportIndexAsync();

        return 6;
    }

    // The categories events are put in.
    public async Task<int> UpdateFrom1Async()
    {
        await CalendarIndexSchema.CreateCategoriesAsync(SchemaBuilder);

        return 2;
    }

    // The index reports read events through, newest first by when they start, a page at a time.
    public async Task<int> UpdateFrom2Async()
    {
        await CreateReportIndexAsync();

        return 3;
    }

    // The column that finds the parts of a resource calendar, such as the fields of a ground.
    public async Task<int> UpdateFrom3Async()
    {
        await CalendarIndexSchema.AddParentAsync(SchemaBuilder);

        return 4;
    }

    // This version upgraded the feed secrets in a deferred task, which a restart or a failure lost for good. The next
    // version asks for the same work in a resumable step, on every site.
    public static int UpdateFrom4()
        => 5;

    // Feed secrets are stored hashed (and protected, to show the address again): the calendars that have a secret from
    // before get its hash and protected copy, and are indexed again, so the index holds the hash. The plain secret stays
    // one release, for a rollback.
    public async Task<int> UpdateFrom5Async()
    {
        await _steps.RequestAtActivationAsync(CalendarFeedTokenBackfill.StepName);

        return 6;
    }

    private Task<bool> CreateReportIndexAsync()
    {
        return IndexTableIndexCreation.CreateIfMissingAsync<CalendarEventIndex>(
            SchemaBuilder,
            "IDX_CalendarEventIndex_Report",
            CalendarsConstants.CollectionName,
            "StartUtc", "Id");
    }
}
