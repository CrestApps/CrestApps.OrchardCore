using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Gives the site's stricter values and the reviews it confirmed.
/// </summary>
public sealed class SiteRulesFactSource : IOutboundFactSource
{
    private readonly OutboundRulesSettingsReader _settings;
    private readonly OutboundRuleConfirmationStore _confirmations;
    private readonly OutboundRulesOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteRulesFactSource"/> class.
    /// </summary>
    /// <param name="settings">The settings reader.</param>
    /// <param name="confirmations">The reviews stated on this site.</param>
    /// <param name="options">The host's settings.</param>
    public SiteRulesFactSource(
        OutboundRulesSettingsReader settings,
        OutboundRuleConfirmationStore confirmations,
        IOptions<OutboundRulesOptions> options)
    {
        _settings = settings;
        _confirmations = confirmations;
        _options = options.Value;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.SiteRules,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        var settings = await _settings.GetAsync();
        var confirmations = await _confirmations.ListAsync();

        return
        [
            OutboundFact.Known(OutboundFactKeys.SiteRules, new SiteRulesFact
            {
                Confirmations = [.. confirmations.Select(item => item.ToFact())],
                RecordOnlyFamilies = (_options.RecordOnlyFamilies ?? []).Where(family => !OutboundRuleEvaluator.IsAlwaysEnforced(family)).ToArray(),
                MaximumAttempts = settings.MaximumAttempts,
                AttemptWindowHours = settings.AttemptWindowHours,
                MaximumAbandonmentPercent = settings.MaximumAbandonmentPercent,
                StopAppliesToEveryChannel = settings.StopAppliesToEveryChannel,
                CallbackRequestDays = settings.CallbackRequestDays,
                RegistryCopyDays = settings.RegistryCopyDays,
            }),
        ];
    }
}
