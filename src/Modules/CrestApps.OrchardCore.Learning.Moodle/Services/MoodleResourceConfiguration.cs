using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Names the script of the move pages.
/// </summary>
internal sealed class MoodleResourceConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest = CreateManifest();

    /// <inheritdoc />
    public void Configure(ResourceManagementOptions options)
        => options.ResourceManifests.Add(_manifest);

    private static ResourceManifest CreateManifest()
    {
        var manifest = new ResourceManifest();

        manifest
            .DefineScript("moodle-move")
            .SetDependencies("ChunkedUpload")
            .SetUrl(
                "~/CrestApps.OrchardCore.Learning.Moodle/scripts/moodle-move.min.js",
                "~/CrestApps.OrchardCore.Learning.Moodle/scripts/moodle-move.js")
            .SetVersion("1.0.0");

        return manifest;
    }
}
