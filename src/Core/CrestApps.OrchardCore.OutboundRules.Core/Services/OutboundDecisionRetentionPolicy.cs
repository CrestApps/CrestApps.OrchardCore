using System.Linq.Expressions;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Retention;
using YesSql;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Removes decisions older than the site keeps them. They are the evidence that a contact was allowed, so they are kept
/// for years, and never for less than <see cref="OutboundRulesSettings.MinimumRetentionDays"/> days.
/// </summary>
public sealed class OutboundDecisionRetentionPolicy : DocumentRetentionPolicyBase<OutboundDecisionRecord, OutboundDecisionIndex>
{
    private readonly OutboundRulesSettingsReader _settings;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundDecisionRetentionPolicy"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="settings">The settings reader.</param>
    public OutboundDecisionRetentionPolicy(
        ISession session,
        OutboundRulesSettingsReader settings)
        : base(session, OutboundRulesConstants.CollectionName)
    {
        _settings = settings;
    }

    /// <inheritdoc/>
    public override string Name => "OutboundDecisions";

    /// <inheritdoc/>
    protected override double GetRetentionDays()
        // The settings come from memory, and a policy is asked for its days by code that doesn't wait.
        => _settings.GetAsync().GetAwaiter().GetResult().RetentionDays;

    /// <inheritdoc/>
    protected override double GetMinimumRetentionDays() => OutboundRulesSettings.MinimumRetentionDays;

    /// <inheritdoc/>
    protected override Expression<Func<OutboundDecisionIndex, bool>> BuildExpiredPredicate(DateTime cutoffUtc)
        => index => index.CreatedUtc < cutoffUtc;
}
