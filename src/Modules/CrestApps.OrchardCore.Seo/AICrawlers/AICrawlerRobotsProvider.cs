using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Seo;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.AICrawlers;

/// <summary>
/// Adds the AI crawler groups of the Advanced SEO settings to the <c>robots.txt</c> file Orchard Core's SEO module
/// serves. Orchard Core's own settings, and a physical <c>robots.txt</c> file that replaces them, keep working.
/// </summary>
internal sealed class AICrawlerRobotsProvider : IRobotsProvider
{
    private readonly ISiteService _siteService;
    private readonly AICrawlerOptions _crawlerOptions;
    private readonly AdminOptions _adminOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICrawlerRobotsProvider"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="crawlerOptions">The known AI crawlers.</param>
    /// <param name="adminOptions">The admin options, which give the admin path.</param>
    public AICrawlerRobotsProvider(
        ISiteService siteService,
        IOptions<AICrawlerOptions> crawlerOptions,
        IOptions<AdminOptions> adminOptions)
    {
        _siteService = siteService;
        _crawlerOptions = crawlerOptions.Value;
        _adminOptions = adminOptions.Value;
    }

    /// <inheritdoc/>
    public async Task<string> GetContentAsync()
    {
        var settings = await _siteService.GetSettingsAsync<AICrawlerSettings>();

        return AICrawlerRobotsWriter.Write(settings, AICrawlerRobotsWriter.Combine(_crawlerOptions.Crawlers, settings.CustomCrawlers), [$"/{_adminOptions.AdminUrlPrefix}"]);
    }
}
