using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Theming;

internal sealed class ResourceManagementOptionsConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest = CreateManifest();

    public void Configure(ResourceManagementOptions options)
        => options.ResourceManifests.Add(_manifest);

    private static ResourceManifest CreateManifest()
    {
        var manifest = new ResourceManifest();

        manifest
            .DefineScript("theme-scheme-picker")
            .SetUrl("~/CrestApps.OrchardCore.Theming/scripts/theme-scheme-picker.min.js", "~/CrestApps.OrchardCore.Theming/scripts/theme-scheme-picker.js")
            .SetVersion("1.0.0");

        manifest
            .DefineScript("theme-scheme-editor")
            .SetUrl("~/CrestApps.OrchardCore.Theming/scripts/theme-scheme-editor.min.js", "~/CrestApps.OrchardCore.Theming/scripts/theme-scheme-editor.js")
            .SetVersion("1.0.0");

        manifest
            .DefineStyle("theme-schemes")
            .SetUrl("~/CrestApps.OrchardCore.Theming/styles/theme-schemes.min.css", "~/CrestApps.OrchardCore.Theming/styles/theme-schemes.css")
            .SetVersion("1.0.0");

        return manifest;
    }
}
