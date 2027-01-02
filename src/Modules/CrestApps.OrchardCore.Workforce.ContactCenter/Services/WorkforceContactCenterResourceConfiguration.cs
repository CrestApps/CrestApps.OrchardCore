using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Workforce.ContactCenter.Services;

/// <summary>
/// The scripts of the Workforce for Contact Center module.
/// </summary>
public sealed class WorkforceContactCenterResourceConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest;

    static WorkforceContactCenterResourceConfiguration()
    {
        _manifest = new ResourceManifest();

        _manifest
            .DefineScript("workforce-adherence-board")
            .SetUrl(
                "~/CrestApps.OrchardCore.Workforce.ContactCenter/scripts/adherence-board.min.js",
                "~/CrestApps.OrchardCore.Workforce.ContactCenter/scripts/adherence-board.js")
            .SetDependencies("crestapps-session")
            .SetVersion("1.0.0");
    }

    /// <inheritdoc/>
    public void Configure(ResourceManagementOptions options)
        => options.ResourceManifests.Add(_manifest);
}
