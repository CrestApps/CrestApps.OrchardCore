using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Core.Migrations;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Banking.Disbursements.Migrations;

/// <summary>
/// Turns on ACH Origination, which Direct Deposit came to depend on when it took over the originator settings and the
/// record of bank files, for a site that had Direct Deposit on before.
/// </summary>
internal sealed class DirectDepositFeatureDependenciesMigrations : DataMigration
{
    private readonly ShellSettings _shellSettings;
    private readonly IShellFeaturesManager _shellFeaturesManager;

    public DirectDepositFeatureDependenciesMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
    {
        _shellSettings = shellSettings;
        _shellFeaturesManager = shellFeaturesManager;
    }

    public async Task<int> CreateAsync()
        => await NewFeatureDependencies.EnableAsync(_shellSettings, _shellFeaturesManager, "enable-direct-deposit-dependencies", AchOriginationConstants.Features.AchOrigination) ? 1 : 0;
}
