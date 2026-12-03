using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Workforce.ContactCenter.Migrations;

/// <summary>
/// Turns on the Orchard Core AI Agent feature on a site upgraded from a release where the Workforce contact center AI
/// tools needed only the AI feature, so they keep working now that they need AI Agent too.
/// </summary>
internal sealed class ForecastingAIAgentFeatureMigrations : DataMigration
{
    private readonly ShellSettings _shellSettings;
    private readonly IShellFeaturesManager _shellFeaturesManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ForecastingAIAgentFeatureMigrations"/> class.
    /// </summary>
    /// <param name="shellSettings">The shell settings.</param>
    /// <param name="shellFeaturesManager">The shell features manager.</param>
    public ForecastingAIAgentFeatureMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
    {
        _shellSettings = shellSettings;
        _shellFeaturesManager = shellFeaturesManager;
    }

    /// <summary>
    /// Turns AI Agent on when it is off.
    /// </summary>
    public Task<int> CreateAsync()
        => FeatureUpgradeMigrations.EnableFeatureAsync(_shellSettings, _shellFeaturesManager, AIFeatureIds.Agent);
}
