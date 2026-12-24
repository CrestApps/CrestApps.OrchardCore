using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.AI.WebMcp.Services;

/// <summary>
/// Defines the WebMCP scripts. They come from the <c>@crestapps/webmcp</c> npm package of CrestApps.Core, which the
/// asset build copies into this module.
/// </summary>
internal sealed class ResourceManagementOptionsConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest;

    static ResourceManagementOptionsConfiguration()
    {
        _manifest = new ResourceManifest();

        // The W3C Web Machine Learning Community Group's reference polyfill. It installs document.modelContext only in
        // browsers without native WebMCP.
        _manifest
            .DefineScript(WebMcpConstants.ResourceNames.Polyfill)
            .SetUrl("~/CrestApps.OrchardCore.AI.WebMcp/scripts/webmcp-polyfill.js", "~/CrestApps.OrchardCore.AI.WebMcp/scripts/webmcp-polyfill.js")
            .SetCdn(WebMcpCdn.DistUrl + "webmcp-polyfill.js", WebMcpCdn.DistUrl + "webmcp-polyfill.js")
            .SetCdnIntegrity(
                "sha384-aEnX8+GGpZs7j3YINfHJw5npl4H6AkfYHQ5KqdgJzScZ5s76I533BzlPrceDInPx",
                "sha384-aEnX8+GGpZs7j3YINfHJw5npl4H6AkfYHQ5KqdgJzScZ5s76I533BzlPrceDInPx")
            .SetVersion("2.0.0");

        _manifest
            .DefineScript(WebMcpConstants.ResourceNames.Script)
            .SetUrl("~/CrestApps.OrchardCore.AI.WebMcp/scripts/webmcp.min.js", "~/CrestApps.OrchardCore.AI.WebMcp/scripts/webmcp.js")
            .SetCdn(WebMcpCdn.DistUrl + "webmcp.min.js", WebMcpCdn.DistUrl + "webmcp.js")
            .SetCdnIntegrity(
                "sha384-CpHyuS2LzN89u7lxIwKuynZuqzsyJ934mb1K1EJyAgrnBZQG3zPgzKEO6f0gg0dF",
                "sha384-Fcvxd1hOmJ7ZMHsCMiheQw+n/qtZXTgW2cjwOv0qXqF5X8xw/dLLjemnobDmSmNL")
            .SetDependencies(WebMcpConstants.ResourceNames.Polyfill)
            .SetVersion("2.0.0");

        _manifest
            .DefineScript(WebMcpConstants.ResourceNames.PageToolsScript)
            .SetUrl("~/CrestApps.OrchardCore.AI.WebMcp/scripts/webmcp-page-tools.min.js", "~/CrestApps.OrchardCore.AI.WebMcp/scripts/webmcp-page-tools.js")
            .SetCdn(WebMcpCdn.DistUrl + "webmcp-page-tools.min.js", WebMcpCdn.DistUrl + "webmcp-page-tools.js")
            .SetCdnIntegrity(
                "sha384-jWbUhFesbdfQDBXnUSAbAm6wLA9CnIuizg03PP4bTeCI/abIb2vLaMzIYjnDKUGc",
                "sha384-+dFJOxhU8de3VCpuBCJD2HfF+CHE3fueC++knLyz7LruDaWKQU25OtNGQ3557OD4")
            .SetDependencies(WebMcpConstants.ResourceNames.Script)
            .SetVersion("2.0.0");
    }

    public void Configure(ResourceManagementOptions options)
    {
        options.ResourceManifests.Add(_manifest);
    }
}
