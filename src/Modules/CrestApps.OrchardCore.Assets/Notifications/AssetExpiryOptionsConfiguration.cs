using CrestApps.OrchardCore.Assets.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.Assets.Notifications;

/// <summary>
/// Reads the expiry notice lead days from the tenant's configuration section <c>CrestApps:Assets</c>.
/// </summary>
internal sealed class AssetExpiryOptionsConfiguration : IConfigureOptions<AssetExpiryOptions>
{
    private readonly IShellConfiguration _shellConfiguration;

    public AssetExpiryOptionsConfiguration(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public void Configure(AssetExpiryOptions options)
        => _shellConfiguration.GetSection("CrestApps:Assets").Bind(options);
}
