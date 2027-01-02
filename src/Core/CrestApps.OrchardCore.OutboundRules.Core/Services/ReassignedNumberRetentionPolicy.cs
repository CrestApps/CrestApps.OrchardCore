using System.Linq.Expressions;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Retention;
using YesSql;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Removes answers about reassigned numbers that are too old to rely on. A decision keeps the answer it relied on.
/// </summary>
public sealed class ReassignedNumberRetentionPolicy : DocumentRetentionPolicyBase<ReassignedNumberRecord, ReassignedNumberIndex>
{
    /// <summary>
    /// The days an answer is kept.
    /// </summary>
    public const double RetentionDays = 90;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReassignedNumberRetentionPolicy"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ReassignedNumberRetentionPolicy(ISession session)
        : base(session, OutboundRulesConstants.CollectionName)
    {
    }

    /// <inheritdoc/>
    public override string Name => "ReassignedNumbers";

    /// <inheritdoc/>
    protected override double GetRetentionDays() => RetentionDays;

    /// <inheritdoc/>
    protected override Expression<Func<ReassignedNumberIndex, bool>> BuildExpiredPredicate(DateTime cutoffUtc)
        => index => index.AskedUtc < cutoffUtc;
}
