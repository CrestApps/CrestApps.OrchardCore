using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Names the script of the backups page.
/// </summary>
internal sealed class SiteBackupsResourceConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest = CreateManifest();

    /// <inheritdoc/>
    public void Configure(ResourceManagementOptions options)
        => options.ResourceManifests.Add(_manifest);

    private static ResourceManifest CreateManifest()
    {
        var manifest = new ResourceManifest();

        manifest
            .DefineScript("site-backups")
            .SetUrl(
                "~/CrestApps.OrchardCore.SiteBackups/scripts/site-backups.min.js",
                "~/CrestApps.OrchardCore.SiteBackups/scripts/site-backups.js")
            .SetVersion("1.0.0");

        return manifest;
    }
}
