using System.Globalization;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Keeps the reviews an administrator of this site stated. Each one is sealed with the site's own key, so one that a
/// recipe or an export of another site brings doesn't count.
/// </summary>
public sealed class OutboundRuleConfirmationStore
{
    private const string SealPurpose = "OutboundRules.Confirmation";

    private readonly ISiteService _siteService;
    private readonly IKeyedHasher _hasher;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleConfirmationStore"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="hasher">The hasher with the site's key.</param>
    public OutboundRuleConfirmationStore(
        ISiteService siteService,
        IKeyedHasher hasher)
    {
        _siteService = siteService;
        _hasher = hasher;
    }

    /// <summary>
    /// Returns the reviews somebody stated on this site, one for each rule.
    /// </summary>
    public async Task<IReadOnlyList<OutboundRuleConfirmation>> ListAsync()
    {
        var stored = await _siteService.GetSettingsAsync<OutboundRuleConfirmations>();

        return
        [
            .. stored.Items
                .Where(item => !string.IsNullOrEmpty(item.RuleId) && string.Equals(item.Seal, GetSeal(item), StringComparison.Ordinal))
                .DistinctBy(item => item.RuleId, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// Adds reviews, each in place of an older one of the same rule.
    /// </summary>
    /// <param name="confirmations">The reviews.</param>
    public async Task SaveAsync(IReadOnlyCollection<OutboundRuleConfirmation> confirmations)
    {
        ArgumentNullException.ThrowIfNull(confirmations);

        foreach (var confirmation in confirmations)
        {
            confirmation.Seal = GetSeal(confirmation);
        }

        var ids = confirmations.Select(item => item.RuleId).ToHashSet(StringComparer.Ordinal);
        var site = await _siteService.LoadSiteSettingsAsync();

        site.Alter<OutboundRuleConfirmations>(stored => stored.Items = [.. stored.Items.Where(item => !ids.Contains(item.RuleId)), .. confirmations]);

        await _siteService.UpdateSiteSettingsAsync(site);
    }

    // The settings keep a time to the second, so the seal looks at no more of it.
    private string GetSeal(OutboundRuleConfirmation confirmation)
        => _hasher.Hash(SealPurpose, string.Join(
            '\n',
            confirmation.RuleId,
            confirmation.RuleHash,
            confirmation.Reviewer,
            confirmation.Reference,
            confirmation.ReviewDue.ToString("O", CultureInfo.InvariantCulture),
            confirmation.UserId,
            (confirmation.ConfirmedUtc.Ticks / TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture)));
}
