using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Skills.Core.Services;

/// <summary>
/// Writes certificates of other systems past the observers and the number sequence.
/// </summary>
internal sealed class CertificateImporter : ICertificateImporter
{
    private readonly CertificationRecordStore _store;
    private readonly CertificationStore _certificationStore;
    private readonly IEnumerable<IAttachmentService> _attachments;
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificateImporter"/> class.
    /// </summary>
    /// <param name="store">The certificates.</param>
    /// <param name="certificationStore">The certifications.</param>
    /// <param name="attachments">The attachments, when that feature is on.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CertificateImporter(
        CertificationRecordStore store,
        CertificationStore certificationStore,
        IEnumerable<IAttachmentService> attachments,
        IClock clock,
        ILocalClock localClock,
        IStringLocalizer<CertificateImporter> stringLocalizer)
    {
        _store = store;
        _certificationStore = certificationStore;
        _attachments = attachments;
        _clock = clock;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<CertificateImportResult> ImportAsync(CertificateImport import, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(import);

        var record = import.Record ?? throw new ArgumentException("The import has no certificate.", nameof(import));
        var result = new CertificateImportResult();
        var certification = string.IsNullOrEmpty(record.CertificationId) ? null : await _certificationStore.FindByIdAsync(record.CertificationId, cancellationToken);

        Check(record, certification, result);

        if (!result.Succeeded)
        {
            return result;
        }

        var existing = await _store.FindFromSourceAsync(record.CertificationId, record.Source, record.SourceId, cancellationToken)
            ?? (string.IsNullOrEmpty(record.ItemId) ? null : await _store.FindByIdAsync(record.ItemId, cancellationToken));

        record.ItemId = existing?.ItemId ?? (string.IsNullOrEmpty(record.ItemId) ? IdGenerator.GenerateId() : record.ItemId);
        record.DocumentId = existing?.DocumentId;

        // As with a certificate recorded here.
        if (record.ExpiresOn is null && record.IssuedOn is { } issuedOn && certification.ValidityMonths is { } months)
        {
            record.ExpiresOn = issuedOn.AddMonths(months).AddDays(-1);
        }

        // Only this site's own certificates have one.
        record.VerificationCode = null;

        await SpendRemindersAsync(record, certification);

        var replaced = import.Document is { Length: > 0 } ? await AttachAsync(import, record, result, cancellationToken) : null;

        if (existing is null)
        {
            record.CreatedUtc = _clock.UtcNow;
            await _store.CreateAsync(record, cancellationToken);
            result.Created = true;
        }
        else
        {
            // Copied onto the instance the session tracks; saving the given one would store a second document.
            DefaultCertificationRecordService.CopyTo(record, existing);
            existing.DocumentId = record.DocumentId;
            existing.RemindersRaised = record.RemindersRaised;
            existing.RemindersExpiresOn = record.RemindersExpiresOn;
            existing.ModifiedUtc = _clock.UtcNow;
            await _store.UpdateAsync(existing, cancellationToken);
        }

        if (!string.IsNullOrEmpty(replaced))
        {
            await _attachments.First().DeleteAsync(replaced, cancellationToken);
        }

        result.Record = existing ?? record;

        return result;
    }

    private void Check(CertificationRecord record, Certification certification, CertificateImportResult result)
    {
        if (record.Subject.IsEmpty)
        {
            result.Errors.Add(S["Choose who holds the certificate."]);
        }

        if (certification is null)
        {
            result.Errors.Add(S["Choose a certification."]);
        }

        if (string.IsNullOrWhiteSpace(record.Source) || string.IsNullOrWhiteSpace(record.SourceId) || string.IsNullOrWhiteSpace(record.ExternalIssuer))
        {
            result.Errors.Add(S["Say who issued the certificate, and which one it is there."]);
        }

        if (record.ExternalCode?.Trim() is { Length: > SkillsConstants.ExternalCodeLength })
        {
            result.Errors.Add(S["The code of the certificate has more than {0} characters.", SkillsConstants.ExternalCodeLength]);
        }

        if (record.IssuedOn is not null && record.ExpiresOn is not null && record.ExpiresOn < record.IssuedOn)
        {
            result.Errors.Add(S["The certificate expires before it was issued."]);
        }

        record.ExternalCode = string.IsNullOrWhiteSpace(record.ExternalCode) ? null : record.ExternalCode.Trim();
        record.ExternalIssuer = record.ExternalIssuer?.Trim();
    }

    // The daily check tells the holder of an expiry, and of each reminder that is due. What lies before today was the
    // business of the other system.
    private async Task SpendRemindersAsync(CertificationRecord record, Certification certification)
    {
        if (record.ExpiresOn is not { } expiresOn)
        {
            return;
        }

        var daysLeft = expiresOn.DayNumber - DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime).DayNumber;

        if (record.Status == CertificationStatus.Valid && daysLeft < 0)
        {
            record.Status = CertificationStatus.Expired;
        }

        record.RemindersExpiresOn = expiresOn;
        record.RemindersRaised = [.. certification.ReminderDays.Where(days => days > daysLeft)];
    }

    private async Task<string> AttachAsync(CertificateImport import, CertificationRecord record, CertificateImportResult result, CancellationToken cancellationToken)
    {
        if (_attachments.FirstOrDefault() is not { } attachments)
        {
            return null;
        }

        var added = await attachments.AddAsync(
        [
            new AttachmentUpload
            {
                Owner = CertificateDocuments.OwnerOf(record.ItemId),
                FileName = import.DocumentName,
                Content = import.Document,
            },
        ], cancellationToken);

        if (!added.Succeeded)
        {
            foreach (var error in added.Errors)
            {
                result.DocumentErrors.Add(error);
            }

            return null;
        }

        var replaced = record.DocumentId;

        record.DocumentId = added.Attachments[0].ItemId;

        return replaced;
    }
}
