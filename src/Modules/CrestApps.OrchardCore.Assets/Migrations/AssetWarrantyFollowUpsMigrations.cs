using CrestApps.OrchardCore.Assets.FollowUps;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Assets.Migrations;

/// <summary>
/// Asks for <see cref="AssetWarrantyFollowUpsStep"/> the first time Assets and Follow-ups are on together.
/// </summary>
internal sealed class AssetWarrantyFollowUpsMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public AssetWarrantyFollowUpsMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await _steps.RequestAsync(AssetWarrantyFollowUpsStep.StepName);

        return 1;
    }
}
