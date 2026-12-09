using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;

namespace CrestApps.OrchardCore.Timeline.Services;

/// <summary>
/// Deletes the files attached to a timeline entry when the entry is deleted with its record, or redacted: the files
/// belong to it, and what was written and what was attached go together. Every way to redact an entry (the timeline
/// card's Redact button, the <c>redactTimelineEntry</c> AI tool) goes through <see cref="ITimelineService.RedactAsync"/>,
/// so each one removes the files.
/// </summary>
internal sealed class TimelineEntryFilesCleanup : ITimelineEntryHandler
{
    private readonly IAttachmentService _attachments;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimelineEntryFilesCleanup"/> class.
    /// </summary>
    /// <param name="attachments">The attachment service.</param>
    public TimelineEntryFilesCleanup(IAttachmentService attachments)
    {
        _attachments = attachments;
    }

    /// <inheritdoc/>
    public Task RedactedAsync(TimelineEntry entry, CancellationToken cancellationToken = default)
        => DeleteFilesAsync(entry, cancellationToken);

    /// <inheritdoc/>
    public Task DeletedAsync(TimelineEntry entry, CancellationToken cancellationToken = default)
        => DeleteFilesAsync(entry, cancellationToken);

    private async Task DeleteFilesAsync(TimelineEntry entry, CancellationToken cancellationToken)
    {
        foreach (var attachmentId in entry?.AttachmentIds ?? [])
        {
            await _attachments.DeleteAsync(attachmentId, cancellationToken);
        }
    }
}
