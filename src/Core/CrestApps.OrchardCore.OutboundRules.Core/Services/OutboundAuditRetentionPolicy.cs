using System.Linq.Expressions;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Retention;
using YesSql;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Removes old checks of past decisions. The decisions stay, and can be checked again.
/// </summary>
public sealed class OutboundAuditRetentionPolicy : DocumentRetentionPolicyBase<OutboundAudit, OutboundAuditIndex>
{
    /// <summary>
    /// How long a check is kept, in days.
    /// </summary>
    public const double RetentionDays = 365;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundAuditRetentionPolicy"/> class.
    /// </summary>
    /// <param name="session">The database session.</param>
    public OutboundAuditRetentionPolicy(ISession session)
        : base(session, OutboundRulesConstants.CollectionName)
    {
    }

    /// <inheritdoc/>
    public override string Name => "OutboundAudits";

    /// <inheritdoc/>
    protected override double GetRetentionDays() => RetentionDays;

    /// <inheritdoc/>
    protected override Expression<Func<OutboundAuditIndex, bool>> BuildExpiredPredicate(DateTime cutoffUtc)
        => index => index.CreatedUtc < cutoffUtc;
}
