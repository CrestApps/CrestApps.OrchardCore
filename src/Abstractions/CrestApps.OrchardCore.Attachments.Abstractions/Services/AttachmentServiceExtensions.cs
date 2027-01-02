using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Attachments.Services;

/// <summary>
/// Helpers for the features that keep files on their records.
/// </summary>
public static class AttachmentServiceExtensions
{
    /// <summary>
    /// Deletes every file of a record, for when the record itself is deleted.
    /// </summary>
    /// <param name="attachments">The attachments.</param>
    /// <param name="owner">The record the files belong to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task DeleteAllAsync(this IAttachmentService attachments, RecordRef owner, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attachments);

        foreach (var attachment in await attachments.ListAsync(owner, cancellationToken))
        {
            await attachments.DeleteAsync(attachment.ItemId, cancellationToken);
        }
    }
}
