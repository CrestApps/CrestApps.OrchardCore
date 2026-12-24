using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Core.Migrations;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Migrations;

/// <summary>
/// Turns on Consent, which the Email Messaging Channel came to depend on when its unsubscribe moved to the shared e-mail
/// preferences page, for a site that had the channel on before.
/// </summary>
internal sealed class EmailChannelFeatureDependenciesMigrations : DataMigration
{
    private readonly ShellSettings _shellSettings;
    private readonly IShellFeaturesManager _shellFeaturesManager;

    public EmailChannelFeatureDependenciesMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
    {
        _shellSettings = shellSettings;
        _shellFeaturesManager = shellFeaturesManager;
    }

    public async Task<int> CreateAsync()
        => await NewFeatureDependencies.EnableAsync(_shellSettings, _shellFeaturesManager, "enable-email-channel-dependencies", ConsentConstants.Features.Consent) ? 1 : 0;
}
