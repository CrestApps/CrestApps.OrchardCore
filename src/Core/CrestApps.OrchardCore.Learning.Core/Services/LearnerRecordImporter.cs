using System.Globalization;
using System.Reflection;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Numbering;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// Writes past learning records straight to the stores.
/// </summary>
public sealed class LearnerRecordImporter : ILearnerRecordImporter
{
    private readonly EnrollmentStore _enrollmentStore;
    private readonly EnrollmentProgressStore _progressStore;
    private readonly INumberSequence _numberSequence;
    private readonly LearningUpkeepOptions _upkeepOptions;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearnerRecordImporter"/> class.
    /// </summary>
    /// <param name="enrollmentStore">The enrollment store.</param>
    /// <param name="progressStore">The progress store.</param>
    /// <param name="numberSequence">The sequence of the enrollment numbers.</param>
    /// <param name="upkeepOptions">The options that say when a notice is due.</param>
    /// <param name="clock">The clock.</param>
    public LearnerRecordImporter(
        EnrollmentStore enrollmentStore,
        EnrollmentProgressStore progressStore,
        INumberSequence numberSequence,
        IOptions<LearningUpkeepOptions> upkeepOptions,
        IClock clock)
    {
        _enrollmentStore = enrollmentStore;
        _progressStore = progressStore;
        _numberSequence = numberSequence;
        _upkeepOptions = upkeepOptions.Value;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<LearnerRecordImportResult> ImportAsync(LearnerRecordImport record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        var enrollment = record.Enrollment ?? throw new ArgumentException("The record has no enrollment.", nameof(record));

        if (string.IsNullOrWhiteSpace(enrollment.UserId) || string.IsNullOrWhiteSpace(enrollment.CourseId))
        {
            throw new ArgumentException("The enrollment names no learner or no course.", nameof(record));
        }

        var existing = string.IsNullOrEmpty(enrollment.ItemId) ? null : await _enrollmentStore.FindByIdAsync(enrollment.ItemId, cancellationToken);

        if (!string.IsNullOrEmpty(enrollment.ImportedFrom))
        {
            await PrepareImportedAsync(enrollment, existing, cancellationToken);
        }

        if (existing is null)
        {
            await _enrollmentStore.CreateAsync(enrollment, cancellationToken);
        }
        else
        {
            // The session tracks the instance it loaded; saving the given one would store a second document.
            CopyOnto(enrollment, existing);
            await _enrollmentStore.SaveAsync(existing, cancellationToken);
            enrollment = existing;
        }

        if (record.Progress is not null)
        {
            await WriteProgressAsync(record.Progress, enrollment, cancellationToken);
        }

        return new LearnerRecordImportResult(enrollment, existing is null);
    }

    private async Task WriteProgressAsync(EnrollmentProgress progress, Enrollment enrollment, CancellationToken cancellationToken)
    {
        var current = await _progressStore.FindByEnrollmentAsync(enrollment.ItemId, cancellationToken);

        progress.ItemId = current?.ItemId ?? progress.ItemId;
        progress.EnrollmentId = enrollment.ItemId;
        progress.UserId = enrollment.UserId;
        progress.CourseId = enrollment.CourseId;

        if (current is null)
        {
            await _progressStore.CreateAsync(progress, cancellationToken);
        }
        else
        {
            CopyOnto(progress, current);
            await _progressStore.SaveAsync(current, cancellationToken);
        }
    }

    private async Task PrepareImportedAsync(Enrollment enrollment, Enrollment existing, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        enrollment.ItemId = existing?.ItemId ?? (string.IsNullOrEmpty(enrollment.ItemId) ? IdGenerator.GenerateId() : enrollment.ItemId);
        enrollment.ImportedUtc = now;
        enrollment.ModifiedUtc ??= now;

        // The dates are written into the markers below in the form they have once they are read back.
        enrollment.CreatedUtc = DateTime.SpecifyKind(enrollment.CreatedUtc == default ? now : enrollment.CreatedUtc, DateTimeKind.Utc);
        enrollment.DueUtc = AsUtc(enrollment.DueUtc);
        enrollment.LastActivityUtc = AsUtc(enrollment.LastActivityUtc);
        enrollment.AccessEndsUtc = AsUtc(enrollment.Grants.Count > 0 ? EnrollmentAccess.ComputeAccessEnds(enrollment.Grants) : enrollment.AccessEndsUtc);

        if (string.IsNullOrEmpty(enrollment.Number))
        {
            enrollment.Number = existing?.Number
                ?? "E" + (await _numberSequence.NextAsync(LearningConstants.EnrollmentNumberSeries, cancellationToken: cancellationToken)).ToString("D6", CultureInfo.InvariantCulture);
        }

        if (enrollment.Status == EnrollmentStatus.Completed)
        {
            enrollment.Completion ??= new CompletionSnapshot { Grade = enrollment.Grade, Passed = enrollment.Passed };
            enrollment.Completion.ImportedFrom = enrollment.ImportedFrom;
            enrollment.CompletedUtc = AsUtc(enrollment.CompletedUtc ?? (enrollment.Completion.CompletedUtc == default ? now : enrollment.Completion.CompletedUtc));
            enrollment.Completion.CompletedUtc = enrollment.CompletedUtc.Value;
        }
        else if (enrollment.Status == EnrollmentStatus.Active && enrollment.AccessEndsUtc <= now)
        {
            // Left active, the upkeep would expire it and tell the learner about a period that ended long ago.
            enrollment.Status = EnrollmentStatus.Expired;
        }

        // What other modules keep on the enrollment stays when the record is carried again.
        foreach (var (name, value) in existing?.Properties ?? new Dictionary<string, object>())
        {
            enrollment.Properties.TryAdd(name, value);
        }

        EnrollmentNoticeMarkers.SpendPassed(enrollment, _upkeepOptions, now);
    }

    private static DateTime? AsUtc(DateTime? value)
        => value is { } date ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : null;

    private static void CopyOnto<T>(T source, T target)
    {
        foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0)
            {
                property.SetValue(target, property.GetValue(source));
            }
        }
    }
}
