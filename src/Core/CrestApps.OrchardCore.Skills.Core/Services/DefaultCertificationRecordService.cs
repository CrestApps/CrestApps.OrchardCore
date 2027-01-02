using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Skills.Core.Indexes;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Skills.Core.Services;

/// <summary>
/// The default <see cref="ICertificationRecordService"/>.
/// </summary>
internal sealed class DefaultCertificationRecordService : ICertificationRecordService
{
    private readonly CertificationRecordStore _store;
    private readonly CertificationStore _certificationStore;
    private readonly IClock _clock;
    private readonly ISession _session;
    private readonly IEnumerable<ICertificationRecordObserver> _observers;
    private readonly IEnumerable<IAttachmentService> _attachments;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public DefaultCertificationRecordService(
        CertificationRecordStore store,
        CertificationStore certificationStore,
        IClock clock,
        ISession session,
        IEnumerable<ICertificationRecordObserver> observers,
        IEnumerable<IAttachmentService> attachments,
        ILogger<DefaultCertificationRecordService> logger,
        IStringLocalizer<DefaultCertificationRecordService> stringLocalizer)
    {
        _store = store;
        _certificationStore = certificationStore;
        _clock = clock;
        _session = session;
        _observers = observers;
        _attachments = attachments;
        _logger = logger;
        S = stringLocalizer;
    }

    public async Task<CertificationRecord> FindByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        return await _store.FindByIdAsync(id, cancellationToken);
    }

    public async Task<SkillsResult> SaveAsync(CertificationRecord record, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        var result = new SkillsResult();

        if (string.IsNullOrEmpty(record.SubjectId))
        {
            result.Fail(S["Choose who holds the certificate."]);
        }

        var certification = string.IsNullOrEmpty(record.CertificationId)
            ? null
            : await _certificationStore.FindByIdAsync(record.CertificationId, cancellationToken);

        if (certification is null)
        {
            result.Fail(S["Choose a certification."]);
        }

        if (certification is not null && record.ExpiresOn is null && record.IssuedOn is { } issuedOn && certification.ValidityMonths is { } months)
        {
            record.ExpiresOn = issuedOn.AddMonths(months).AddDays(-1);
        }

        if (record.IssuedOn is not null && record.ExpiresOn is not null && record.ExpiresOn < record.IssuedOn)
        {
            result.Fail(S["The certificate expires before it was issued."]);
        }

        if (certification is not null
            && record.Status == CertificationStatus.Valid
            && certification.RequiresDocument
            && string.IsNullOrEmpty(record.VerificationCode)
            && string.IsNullOrEmpty(record.ExternalIssuer)
            && !await HasDocumentAsync(record, cancellationToken))
        {
            result.Fail(S["Add a copy of the certificate before marking it valid."]);
        }

        if (!result.Succeeded)
        {
            return result;
        }

        var now = _clock.UtcNow;
        var stored = string.IsNullOrEmpty(record.ItemId)
            ? null
            : await _store.FindByIdAsync(record.ItemId, cancellationToken);

        record.Number = string.IsNullOrWhiteSpace(record.Number) ? null : record.Number.Trim();
        record.SubjectName = string.IsNullOrWhiteSpace(record.SubjectName) ? null : record.SubjectName.Trim();

        if (stored is null)
        {
            record.CreatedUtc = now;
            await _store.CreateAsync(record, cancellationToken);

            return result;
        }

        // A record built outside this session (an API body, a recipe, an earlier request) is copied onto the stored
        // one: saving the outside object itself would add a second document with the same id.
        if (!ReferenceEquals(stored, record))
        {
            CopyTo(record, stored);
        }

        stored.ModifiedUtc = now;
        await _store.UpdateAsync(stored, cancellationToken);

        return result;
    }

    public async Task<SkillsResult> VerifyAsync(string id, string actor, CancellationToken cancellationToken = default)
    {
        var result = new SkillsResult();
        var record = await FindByIdAsync(id, cancellationToken);

        if (record is null)
        {
            result.Fail(S["The certificate doesn't exist."]);

            return result;
        }

        var previousStatus = record.Status;

        record.Status = CertificationStatus.Valid;
        record.VerifiedBy = actor;
        record.VerifiedUtc = _clock.UtcNow;

        var saved = await SaveAsync(record, actor, cancellationToken);

        if (!saved.Succeeded)
        {
            record.Status = previousStatus;
            record.VerifiedBy = null;
            record.VerifiedUtc = null;

            return saved;
        }

        // A certificate checked again changes nothing anyone needs to hear about.
        if (previousStatus != CertificationStatus.Valid)
        {
            // Committed before anyone hears of it, so the holder never hears of a check that was rolled back.
            await _session.SaveChangesAsync(cancellationToken);
            await NotifyAsync(record, actor, (observer, context) => observer.VerifiedAsync(context, cancellationToken), cancellationToken);
        }

        return saved;
    }

    public async Task<SkillsResult> RejectAsync(string id, string actor, string reason, CancellationToken cancellationToken = default)
    {
        var result = new SkillsResult();
        var record = await FindByIdAsync(id, cancellationToken);

        if (record is null)
        {
            result.Fail(S["The certificate doesn't exist."]);

            return result;
        }

        if (record.Status != CertificationStatus.Pending)
        {
            result.Fail(S["Only a certificate waiting for a check can be rejected."]);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            result.Fail(S["Say why the certificate is rejected; the holder is told."]);
        }

        if (!result.Succeeded)
        {
            return result;
        }

        record.Status = CertificationStatus.Rejected;
        record.RejectedReason = reason.Trim();
        record.RejectedBy = actor;
        record.RejectedUtc = _clock.UtcNow;

        var saved = await SaveAsync(record, actor, cancellationToken);

        if (!saved.Succeeded)
        {
            return saved;
        }

        await _session.SaveChangesAsync(cancellationToken);
        await NotifyAsync(record, actor, (observer, context) => observer.RejectedAsync(context, cancellationToken), cancellationToken);

        return saved;
    }

    public async Task<SkillsResult> RevokeAsync(string id, string actor, string reason, CancellationToken cancellationToken = default)
    {
        var result = new SkillsResult();
        var record = await FindByIdAsync(id, cancellationToken);

        if (record is null)
        {
            result.Fail(S["The certificate doesn't exist."]);

            return result;
        }

        // A second revocation changes nothing: who revoked it, when and why stay as first recorded, and nobody is
        // told again.
        if (record.Status == CertificationStatus.Revoked)
        {
            return result;
        }

        record.Status = CertificationStatus.Revoked;
        record.RevokedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        record.RevokedBy = actor;
        record.RevokedUtc = _clock.UtcNow;

        var saved = await SaveAsync(record, actor, cancellationToken);

        if (!saved.Succeeded)
        {
            return saved;
        }

        // The revocation is committed before anyone hears of it, so the verification page shows it at once and an
        // observer never acts on a revocation that was rolled back.
        await _session.SaveChangesAsync(cancellationToken);

        var context = new CertificationRecordContext
        {
            Record = record,
            Certification = await _certificationStore.FindByIdAsync(record.CertificationId, cancellationToken),
            Actor = actor,
        };

        await CertificationRecordObservers.NotifyAsync(_observers, observer => observer.RevokedAsync(context, cancellationToken), record, _logger);

        return saved;
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        var record = await FindByIdAsync(id, cancellationToken);

        if (record is null)
        {
            return false;
        }

        if (!await _store.DeleteAsync(record, cancellationToken))
        {
            return false;
        }

        // The copies of the certificate belong to it and go with it.
        if (_attachments.FirstOrDefault() is { } attachments)
        {
            foreach (var attachment in await attachments.ListAsync(CertificateDocuments.OwnerOf(record.ItemId), cancellationToken))
            {
                await attachments.DeleteAsync(attachment.ItemId, cancellationToken);
            }
        }

        return true;
    }

    public Task<IReadOnlyList<CertificationRecord>> GetForSubjectAsync(SkillSubject subject, CancellationToken cancellationToken = default)
    {
        if (subject.IsEmpty)
        {
            return Task.FromResult<IReadOnlyList<CertificationRecord>>([]);
        }

        return _store.ListForSubjectAsync(subject, cancellationToken);
    }

    public async Task<bool> IsValidOnAsync(SkillSubject subject, string certificationId, DateOnly date, CancellationToken cancellationToken = default)
    {
        var records = await GetForSubjectAsync(subject, cancellationToken);

        return records.Any(record => record.CertificationId == certificationId && record.IsValidOn(date));
    }

    public Task<(int Count, IReadOnlyList<CertificationRecord> Items)> PageAsync(CertificationRecordQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        return _store.PageAsync(query, skip, take, cancellationToken);
    }

    public async Task<IReadOnlyList<CertificationRecord>> FindByExternalCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        if (CertificationRecordIndex.NormalizeExternalCode(code) is not { Length: <= SkillsConstants.ExternalCodeLength } normalized)
        {
            return [];
        }

        var found = await _store.ListByExternalCodeAsync(normalized, cancellationToken);
        var exact = found.Where(record => string.Equals(record.ExternalCode, code.Trim(), StringComparison.Ordinal)).ToArray();

        // People may type a code in another case than it was printed in. Two codes that differ only in case are two codes.
        return exact.Length > 0 ? exact : found;
    }

    // The copy of the certificate (DocumentId) is not copied: it is a private file attached to this certificate through
    // its editor, which a record built elsewhere (an API body, a recipe) can neither name nor replace.
    internal static void CopyTo(CertificationRecord source, CertificationRecord target)
    {
        target.SubjectKind = source.SubjectKind;
        target.SubjectId = source.SubjectId;
        target.SubjectName = source.SubjectName;
        target.CertificationId = source.CertificationId;
        target.Number = source.Number;
        target.IssuedOn = source.IssuedOn;
        target.ExpiresOn = source.ExpiresOn;
        target.Status = source.Status;
        target.VerifiedBy = source.VerifiedBy;
        target.VerifiedUtc = source.VerifiedUtc;
        target.Notes = source.Notes;
        target.Source = source.Source;
        target.SourceId = source.SourceId;
        target.Evidence = source.Evidence;
        target.VerificationCode = source.VerificationCode;
        target.ExternalCode = source.ExternalCode;
        target.ExternalIssuer = source.ExternalIssuer;
        target.PreviousRecordId = source.PreviousRecordId;
        target.RenewedByRecordId = source.RenewedByRecordId;
        target.RevokedReason = source.RevokedReason;
        target.RevokedBy = source.RevokedBy;
        target.RevokedUtc = source.RevokedUtc;
        target.SubmittedByHolder = source.SubmittedByHolder;
        target.RejectedReason = source.RejectedReason;
        target.RejectedBy = source.RejectedBy;
        target.RejectedUtc = source.RejectedUtc;
        target.Properties = source.Properties;
    }

    private async Task NotifyAsync(CertificationRecord record, string actor, Func<ICertificationRecordObserver, CertificationRecordContext, Task> notify, CancellationToken cancellationToken)
    {
        var context = new CertificationRecordContext
        {
            Record = record,
            Certification = await _certificationStore.FindByIdAsync(record.CertificationId, cancellationToken),
            Actor = actor,
        };

        await CertificationRecordObservers.NotifyAsync(_observers, observer => notify(observer, context), record, _logger);
    }

    // A copy counts only when it is a file attached to this very certificate, so an id taken from another record, or a
    // file that is gone, never makes a certificate valid.
    private async Task<bool> HasDocumentAsync(CertificationRecord record, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(record.DocumentId) || string.IsNullOrEmpty(record.ItemId) || _attachments.FirstOrDefault() is not { } attachments)
        {
            return false;
        }

        var attachment = await attachments.FindAsync(record.DocumentId, cancellationToken);

        return attachment is not null && attachment.Owner == CertificateDocuments.OwnerOf(record.ItemId);
    }
}
