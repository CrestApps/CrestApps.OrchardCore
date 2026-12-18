using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Seo;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.AICrawlers;

/// <summary>
/// Adds the AI crawler groups of the Robots settings to the <c>robots.txt</c> file Orchard Core's SEO module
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
    /// <param name="adminOptions">The admin options, for the admin path.</param>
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
        var crawlers = AICrawlerRobotsWriter.Combine(_crawlerOptions.Crawlers, settings.CustomCrawlers);

        return AICrawlerRobotsWriter.Write(settings, crawlers, await GetInheritedRulesAsync());
    }

    /// <summary>
    /// Gets the rules the allowed AI crawlers keep: the admin path, then the rules of the <c>User-agent: *</c> group
    /// the other providers write, such as Orchard Core's Robots settings. An allowed crawler gets a group of its own
    /// and then follows only that group, so these are repeated in it.
    /// </summary>
    private async Task<IEnumerable<string>> GetInheritedRulesAsync()
    {
        // Orchard Core's robots middleware takes its providers from the tenant's root services, so the reader, which
        // is scoped and takes every provider (this one included), comes from the current scope when it is needed.
        var others = await ShellScope.Services.GetRequiredService<RobotsTxtReader>().ReadWithoutAICrawlersAsync();

        return [$"Disallow: /{_adminOptions.AdminUrlPrefix}", .. RobotsTxtRules.Parse(others).AllAgentRules];
    }
}
