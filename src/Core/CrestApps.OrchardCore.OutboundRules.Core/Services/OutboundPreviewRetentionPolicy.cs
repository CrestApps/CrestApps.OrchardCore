using System.Linq.Expressions;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Retention;
using YesSql;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Removes old checks of campaigns. They say what the rules answered on one day, and name people.
/// </summary>
public sealed class OutboundPreviewRetentionPolicy : DocumentRetentionPolicyBase<OutboundPreview, OutboundPreviewIndex>
{
    /// <summary>
    /// The days a check is kept.
    /// </summary>
    public const double RetentionDays = 30;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundPreviewRetentionPolicy"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public OutboundPreviewRetentionPolicy(ISession session)
        : base(session, OutboundRulesConstants.CollectionName)
    {
    }

    /// <inheritdoc/>
    public override string Name => "OutboundPreviews";

    /// <inheritdoc/>
    protected override double GetRetentionDays() => RetentionDays;

    /// <inheritdoc/>
    protected override Expression<Func<OutboundPreviewIndex, bool>> BuildExpiredPredicate(DateTime cutoffUtc)
        => index => index.CreatedUtc < cutoffUtc;
}
