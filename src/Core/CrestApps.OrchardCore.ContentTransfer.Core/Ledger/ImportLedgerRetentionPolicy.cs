using System.Linq.Expressions;
using CrestApps.OrchardCore.YesSql.Core.Retention;
using Microsoft.Extensions.Options;
using YesSql;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Deletes the rows of dry runs <see cref="ImportLedgerOptions.DryRunRetentionDays"/> days after they were written. The
/// run keeps its totals, and the rows of real runs are never deleted.
/// </summary>
public sealed class ImportLedgerRetentionPolicy : DocumentRetentionPolicyBase<ImportLedgerEntry, ImportLedgerEntryIndex>
{
    private readonly ImportLedgerOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportLedgerRetentionPolicy"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="options">The ledger's options.</param>
    public ImportLedgerRetentionPolicy(
        ISession session,
        IOptions<ImportLedgerOptions> options)
        : base(session, ImportLedgerConstants.CollectionName)
    {
        _options = options.Value;
    }

    /// <inheritdoc/>
    public override string Name => "ImportLedgerDryRuns";

    /// <inheritdoc/>
    protected override double GetRetentionDays() => _options.DryRunRetentionDays;

    /// <inheritdoc/>
    protected override double GetMinimumRetentionDays() => 1;

    /// <inheritdoc/>
    protected override Expression<Func<ImportLedgerEntryIndex, bool>> BuildExpiredPredicate(DateTime cutoffUtc)
        => index => index.IsDryRun && index.ModifiedUtc < cutoffUtc;
}
