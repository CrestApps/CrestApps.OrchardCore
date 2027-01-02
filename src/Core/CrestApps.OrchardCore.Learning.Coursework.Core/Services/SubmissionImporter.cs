using System.Reflection;
using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Coursework.Core.Services;

/// <summary>
/// Writes past submissions straight to the store.
/// </summary>
public sealed class SubmissionImporter : ISubmissionImporter
{
    private static readonly PropertyInfo[] _properties =
    [
        .. typeof(Submission).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0),
    ];

    private readonly SubmissionStore _store;
    private readonly IProtectedFileStore<CourseworkFiles> _files;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubmissionImporter"/> class.
    /// </summary>
    /// <param name="store">The submission store.</param>
    /// <param name="files">The protected files of coursework.</param>
    /// <param name="clock">The clock.</param>
    public SubmissionImporter(SubmissionStore store, IProtectedFileStore<CourseworkFiles> files, IClock clock)
    {
        _store = store;
        _files = files;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<SubmissionImportResult> ImportAsync(SubmissionImport import, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(import);

        var submission = import.Submission ?? throw new ArgumentException("The import has no submission.", nameof(import));

        if (string.IsNullOrWhiteSpace(submission.CourseworkId) || string.IsNullOrWhiteSpace(submission.EnrollmentId))
        {
            throw new ArgumentException("The submission names no coursework or no enrollment.", nameof(import));
        }

        var existing = string.IsNullOrEmpty(submission.ItemId) ? null : await _store.FindByIdAsync(submission.ItemId, cancellationToken);

        if (string.IsNullOrEmpty(submission.ItemId))
        {
            submission.ItemId = IdGenerator.GenerateId();
        }

        if (!string.IsNullOrEmpty(submission.ImportedFrom))
        {
            submission.ImportedUtc = existing?.ImportedUtc ?? _clock.UtcNow;
        }

        if (import.Files is not null)
        {
            submission.Files = await SaveFilesAsync(submission.ItemId, import.Files, existing?.Files ?? [], cancellationToken);
        }

        if (import.FeedbackFiles is not null)
        {
            submission.FeedbackFiles = await SaveFilesAsync(submission.ItemId, import.FeedbackFiles, existing?.FeedbackFiles ?? [], cancellationToken);
        }

        if (existing is null)
        {
            await _store.CreateAsync(submission, cancellationToken);

            return new SubmissionImportResult(submission, Created: true);
        }

        // Copied onto the instance the session tracks; saving the given one would store a second document.
        Array.ForEach(_properties, property => property.SetValue(existing, property.GetValue(submission)));
        await _store.UpdateAsync(existing, cancellationToken);

        return new SubmissionImportResult(existing, Created: false);
    }

    private async Task<List<SubmissionFile>> SaveFilesAsync(string submissionId, IReadOnlyList<SubmissionFileImport> files, List<SubmissionFile> replaced, CancellationToken cancellationToken)
    {
        var touched = replaced.Select(file => file.FileId).ToList();
        var saved = new List<SubmissionFile>();

        if (touched.Count > 0 || files.Count > 0)
        {
            // Files aren't part of the transaction. Once it is over, those the stored submission doesn't name go: the
            // replaced ones after a commit, the new ones when it failed.
            ShellScope.AddDeferredTask(scope => RemoveUnusedAsync(scope.ServiceProvider, submissionId, touched));
        }

        foreach (var file in files)
        {
            await using var content = await file.OpenAsync(cancellationToken);
            var stored = await _files.SaveAsync(file.FileName, content, cancellationToken);

            touched.Add(stored.FileId);
            saved.Add(new SubmissionFile { FileId = stored.FileId, FileName = stored.FileName, Size = stored.Size });
        }

        return saved;
    }

    private static async Task RemoveUnusedAsync(IServiceProvider services, string submissionId, List<string> fileIds)
    {
        var submission = await services.GetRequiredService<SubmissionStore>().FindByIdAsync(submissionId);
        var used = (submission is null ? [] : submission.Files.Concat(submission.FeedbackFiles)).Select(file => file.FileId).ToHashSet(StringComparer.Ordinal);
        var files = services.GetRequiredService<IProtectedFileStore<CourseworkFiles>>();

        foreach (var fileId in fileIds.Where(id => !string.IsNullOrEmpty(id) && !used.Contains(id)))
        {
            await files.DeleteAsync(fileId);
        }
    }
}
