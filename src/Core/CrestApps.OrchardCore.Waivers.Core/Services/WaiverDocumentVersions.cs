using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Publishes new versions of a waiver document's text.
/// </summary>
public static class WaiverDocumentVersions
{
    /// <summary>
    /// Publishes a text as the document's next version, unless it is the current version's text already.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="body">The text, already sanitized.</param>
    /// <param name="requiresResign">Whether everyone who signed an earlier version must sign this one. The first version
    /// always counts as asking for signatures.</param>
    /// <param name="changeNote">What changed, or <see langword="null"/>.</param>
    /// <param name="utcNow">The current time, in UTC.</param>
    /// <param name="userId">The id of the user who publishes it.</param>
    /// <returns>The version published, or <see langword="null"/> when the text is empty or did not change.</returns>
    public static WaiverDocumentVersion Publish(WaiverDocument document, string body, bool requiresResign, string changeNote, DateTime utcNow, string userId)
    {
        ArgumentNullException.ThrowIfNull(document);

        var text = body?.Trim();

        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        document.Versions ??= [];

        var current = document.GetCurrentVersion();

        if (current is not null && string.Equals(current.Body?.Trim(), text, StringComparison.Ordinal))
        {
            return null;
        }

        var version = new WaiverDocumentVersion
        {
            Number = (current?.Number ?? 0) + 1,
            Body = text,
            RequiresResign = current is null || requiresResign,
            ChangeNote = string.IsNullOrWhiteSpace(changeNote) ? null : changeNote.Trim(),
            PublishedUtc = utcNow,
            PublishedByUserId = userId,
        };

        document.Versions.Add(version);

        return version;
    }
}
