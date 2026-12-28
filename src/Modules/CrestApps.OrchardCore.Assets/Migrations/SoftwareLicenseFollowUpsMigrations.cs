using CrestApps.OrchardCore.Assets.FollowUps;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Assets.Migrations;

/// <summary>
/// Asks for <see cref="SoftwareLicenseFollowUpsStep"/> the first time Software Licenses and Follow-ups are on together.
/// </summary>
internal sealed class SoftwareLicenseFollowUpsMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public SoftwareLicenseFollowUpsMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await _steps.RequestAsync(SoftwareLicenseFollowUpsStep.StepName);

        return 1;
    }
}
