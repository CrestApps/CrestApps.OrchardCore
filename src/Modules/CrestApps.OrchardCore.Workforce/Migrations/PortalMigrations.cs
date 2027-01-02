using CrestApps.OrchardCore.Workforce.Core.Indexes;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Workforce.Migrations;

internal sealed class PortalMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public PortalMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await PortalIndexSchema.CreateAsync(SchemaBuilder);
        await PortalIndexSchema.CreateStaffFeedIndexAsync(SchemaBuilder);

        return 5;
    }

    public async Task<int> UpdateFrom1Async()
    {
        await PortalIndexSchema.CreateShiftReminderLogAsync(SchemaBuilder);

        return 2;
    }

    // Workers became staff members, kept in the Staff collection: their feed secrets are indexed there.
    public async Task<int> UpdateFrom2Async()
    {
        await PortalIndexSchema.CreateStaffFeedIndexAsync(SchemaBuilder);

        return 3;
    }

    // This version upgraded the feed secrets in a deferred task, which a restart or a failure lost for good. The next
    // version asks for the same work in a resumable step, on every site.
    public static int UpdateFrom3()
        => 4;

    // Feed secrets are stored hashed and protected: the workers whose secret is from before get both. The plain secret
    // stays one release, for a rollback. On an upgrade from before Staff the step can run before the workers move, and
    // find none: the move upgrades each worker it moves, and showing a worker's feed address upgrades any secret both
    // missed.
    public async Task<int> UpdateFrom4Async()
    {
        await _steps.RequestAtActivationAsync(WorkerFeedTokenBackfill.StepName);

        return 5;
    }
}
