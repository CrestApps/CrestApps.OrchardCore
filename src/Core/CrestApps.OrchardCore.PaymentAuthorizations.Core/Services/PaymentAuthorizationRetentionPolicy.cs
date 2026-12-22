using System.Linq.Expressions;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.YesSql.Core.Retention;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Deletes authorizations whose own time to be kept is over, with their charges, their evidence and their timeline, which
/// names the signer, and keeps an audit entry of each. An authorization that waits or is active has no such time, so it is never deleted.
/// </summary>
public sealed class PaymentAuthorizationRetentionPolicy : DocumentRetentionPolicyBase<PaymentAuthorization, PaymentAuthorizationIndex>
{
    private readonly PaymentAuthorizationUseStore _uses;
    private readonly PaymentAuthorizationAuditStore _audit;
    private readonly ISignatureRequestService _signatures;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationRetentionPolicy"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="uses">The charges.</param>
    /// <param name="audit">The audit entries.</param>
    /// <param name="signatures">Holds the evidence.</param>
    /// <param name="services">Gives the timeline, when that feature is on.</param>
    /// <param name="clock">The clock.</param>
    public PaymentAuthorizationRetentionPolicy(
        ISession session,
        PaymentAuthorizationUseStore uses,
        PaymentAuthorizationAuditStore audit,
        ISignatureRequestService signatures,
        IServiceProvider services,
        IClock clock)
        : base(session, PaymentAuthorizationsConstants.CollectionName)
    {
        _uses = uses;
        _audit = audit;
        _signatures = signatures;
        _services = services;
        _clock = clock;
    }

    /// <inheritdoc/>
    public override string Name => "PaymentAuthorizations";

    /// <inheritdoc/>
    public override bool TryGetCutoff(DateTime nowUtc, out DateTime cutoffUtc)
    {
        // Each authorization holds the time it is kept until, so the time to compare it with is now.
        cutoffUtc = nowUtc;

        return true;
    }

    /// <inheritdoc/>
    protected override double GetRetentionDays() => 0;

    /// <inheritdoc/>
    protected override Expression<Func<PaymentAuthorizationIndex, bool>> BuildExpiredPredicate(DateTime cutoffUtc)
    {
        var pending = (int)PaymentAuthorizationStatus.Pending;
        var active = (int)PaymentAuthorizationStatus.Active;

        return index => index.RetainUntilUtc < cutoffUtc && index.Status != pending && index.Status != active;
    }

    /// <inheritdoc/>
    protected override async Task<bool> TryPrepareForDeletionAsync(PaymentAuthorization record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);

        var now = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);

        // Read from the document again: the index only says where to look.
        if (record.Status is not (PaymentAuthorizationStatus.Revoked or PaymentAuthorizationStatus.Expired or PaymentAuthorizationStatus.Cancelled)
            || record.RetainUntilUtc is not { } retainUntil
            || retainUntil > now)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(record.SignatureRequestId)
            && !await _signatures.DeleteAsync(record.SignatureRequestId, cancellationToken)
            && await _signatures.FindAsync(record.SignatureRequestId, cancellationToken) is { Status: SignatureRequestStatus.Pending })
        {
            // Its link still works, so the authorization stays until the request is closed.
            return false;
        }

        if (_services.GetService<ITimelineService>() is { } timeline)
        {
            // It says who was asked and who signed, by name and e-mail address, and nothing could find it for an erasure once
            // the authorization is gone.
            await timeline.DeleteAllAsync(new RecordRef(PaymentAuthorizationsConstants.RecordKind, record.ItemId), cancellationToken);
        }

        var charges = await _uses.DeleteForAuthorizationAsync(record.ItemId, cancellationToken);

        await _audit.CreateAsync(new PaymentAuthorizationAuditEntry
        {
            AuthorizationId = record.ItemId,
            Payer = record.Payer,
            Rail = record.Rail,
            Status = record.Status,
            TextVersion = record.TextVersion,
            TextSha256 = record.TextSha256,
            SignatureRequestId = record.SignatureRequestId,
            ChargeCount = charges,
            CreatedUtc = record.CreatedUtc,
            GrantedUtc = record.GrantedUtc,
            EndedUtc = record.EndedUtc,
            RetainUntilUtc = record.RetainUntilUtc,
            DeletedUtc = now,
        }, cancellationToken);

        return true;
    }
}
