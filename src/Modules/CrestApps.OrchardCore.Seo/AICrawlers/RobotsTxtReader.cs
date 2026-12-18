using System.Text;
using OrchardCore.Modules.FileProviders;
using OrchardCore.Seo;

namespace CrestApps.OrchardCore.Seo.AICrawlers;

/// <summary>
/// Reads the <c>robots.txt</c> the site serves, the way Orchard Core's robots middleware builds it, for the settings
/// preview and the audit.
/// </summary>
internal sealed class RobotsTxtReader
{
    private const int MaxLength = 50_000;

    private readonly IStaticFileProvider _staticFileProvider;
    private readonly IEnumerable<IRobotsProvider> _robotsProviders;

    /// <summary>
    /// Initializes a new instance of the <see cref="RobotsTxtReader"/> class.
    /// </summary>
    /// <param name="staticFileProvider">The static file provider, which may hold a physical <c>robots.txt</c>.</param>
    /// <param name="robotsProviders">The robots providers.</param>
    public RobotsTxtReader(
        IStaticFileProvider staticFileProvider,
        IEnumerable<IRobotsProvider> robotsProviders)
    {
        _staticFileProvider = staticFileProvider;
        _robotsProviders = robotsProviders;
    }

    /// <summary>
    /// Reads the <c>robots.txt</c> the site serves.
    /// </summary>
    /// <returns>The content, and whether a physical file replaces the generated one.</returns>
    public async Task<(string Content, bool FromFile)> ReadAsync()
    {
        var file = _staticFileProvider.GetFileInfo(SeoConstants.RobotsFileName);

        if (file.Exists)
        {
            await using var stream = file.CreateReadStream();
            using var reader = new StreamReader(stream);
            var buffer = new char[MaxLength];
            var length = await reader.ReadBlockAsync(buffer.AsMemory());

            return (new string(buffer, 0, length), true);
        }

        return (await BuildAsync(includeAICrawlers: true), false);
    }

    /// <summary>
    /// Reads what the other <c>robots.txt</c> providers write, such as Orchard Core's Robots settings and the
    /// sitemaps, without the AI crawler groups.
    /// </summary>
    /// <returns>The content.</returns>
    public Task<string> ReadWithoutAICrawlersAsync()
        => BuildAsync(includeAICrawlers: false);

    private async Task<string> BuildAsync(bool includeAICrawlers)
    {
        var content = new StringBuilder();

        // The order of Orchard Core's middleware: the provider registered last writes first.
        foreach (var provider in _robotsProviders.Reverse())
        {
            if (!includeAICrawlers && provider is AICrawlerRobotsProvider)
            {
                continue;
            }

            var item = (await provider.GetContentAsync())?.Trim();

            if (!string.IsNullOrEmpty(item))
            {
                content.AppendLine(item);
            }
        }

        return content.ToString();
    }
}
