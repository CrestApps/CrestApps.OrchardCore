using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ContentTransfer.Services;

internal sealed class ResourceManagementOptionsConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest;

    static ResourceManagementOptionsConfiguration()
    {
        _manifest = new ResourceManifest();

        _manifest
            .DefineScript("ChunkedUpload")
            .SetUrl(
                "~/CrestApps.OrchardCore.ContentTransfer/scripts/chunked-upload.min.js",
                "~/CrestApps.OrchardCore.ContentTransfer/scripts/chunked-upload.js")
            .SetVersion("1.0.0");

        _manifest
            .DefineScript("ContentTransferImport")
            .SetDependencies("ChunkedUpload")
            .SetUrl(
                "~/CrestApps.OrchardCore.ContentTransfer/scripts/content-transfer-import.min.js",
                "~/CrestApps.OrchardCore.ContentTransfer/scripts/content-transfer-import.js")
            .SetVersion("1.1.0");
    }

    /// <summary>
    /// Adds the Content Transfer resource manifest to the resource management options.
    /// </summary>
    /// <param name="options">The resource management options to configure.</param>
    public void Configure(ResourceManagementOptions options)
    {
        options.ResourceManifests.Add(_manifest);
    }
}
