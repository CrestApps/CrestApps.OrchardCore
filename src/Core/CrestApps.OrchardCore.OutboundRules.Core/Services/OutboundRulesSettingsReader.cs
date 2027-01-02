using CrestApps.OrchardCore.OutboundRules.Core.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Reads what the site added to the law.
/// </summary>
public sealed class OutboundRulesSettingsReader
{
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRulesSettingsReader"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    public OutboundRulesSettingsReader(ISiteService siteService)
    {
        _siteService = siteService;
    }

    /// <summary>
    /// Returns the settings.
    /// </summary>
    public Task<OutboundRulesSettings> GetAsync()
        => _siteService.GetSettingsAsync<OutboundRulesSettings>();

    /// <summary>
    /// Returns the rules the site's own lawyer reviewed.
    /// </summary>
    public Task<OutboundRuleConfirmations> GetConfirmationsAsync()
        => _siteService.GetSettingsAsync<OutboundRuleConfirmations>();
}
