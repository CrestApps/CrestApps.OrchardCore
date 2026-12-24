namespace CrestApps.OrchardCore;

/// <summary>
/// Where the <c>@crestapps/webmcp</c> package's scripts are served from, so the version is written in one place.
/// </summary>
public static class WebMcpCdn
{
    /// <summary>
    /// The version of <c>@crestapps/webmcp</c> the resource manifests use. It must match the module's package.json.
    /// </summary>
    public const string Version = "2.0.0-preview.304";

    /// <summary>
    /// The URL of the package's <c>dist</c> folder, ending with a slash.
    /// </summary>
    public const string DistUrl = "https://cdn.jsdelivr.net/npm/@crestapps/webmcp@" + Version + "/dist/";
}
