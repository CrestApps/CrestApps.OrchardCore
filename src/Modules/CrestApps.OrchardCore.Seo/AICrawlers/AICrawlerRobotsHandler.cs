using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Seo;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.AICrawlers;

/// <summary>
/// Adds the AI crawler rules of the Robots settings to the <c>robots.txt</c> file Orchard Core builds. A static
/// <c>robots.txt</c> file of the tenant still replaces the whole file.
/// </summary>
/// <remarks>
/// It copies the rules of the <c>User-agent: *</c> group, so it is registered by <see cref="AICrawlerRobotsStartup"/>,
/// which runs after the startups of the other handlers.
/// </remarks>
internal sealed class AICrawlerRobotsHandler : IRobotsHandler
{
    private readonly ISiteService _siteService;
    private readonly AICrawlerOptions _crawlerOptions;
    private readonly AdminOptions _adminOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICrawlerRobotsHandler"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="crawlerOptions">The known AI crawlers.</param>
    /// <param name="adminOptions">The admin options, for the admin path.</param>
    public AICrawlerRobotsHandler(
        ISiteService siteService,
        IOptions<AICrawlerOptions> crawlerOptions,
        IOptions<AdminOptions> adminOptions)
    {
        _siteService = siteService;
        _crawlerOptions = crawlerOptions.Value;
        _adminOptions = adminOptions.Value;
    }

    /// <inheritdoc/>
    public async Task BuildAsync(RobotsBuilder builder)
    {
        var settings = await _siteService.GetSettingsAsync<AICrawlerSettings>();
        var crawlers = AICrawlerRobotsWriter.Combine(_crawlerOptions.Crawlers, settings.CustomCrawlers);

        AICrawlerRobotsWriter.Write(builder, settings, crawlers, $"/{_adminOptions.AdminUrlPrefix}");
    }
}
