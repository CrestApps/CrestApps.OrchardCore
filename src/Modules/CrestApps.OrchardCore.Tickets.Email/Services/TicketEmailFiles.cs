using CrestApps.Core.Support;
using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Keeps the files of an inbound e-mail on its ticket, in the attachment store, when the Attachments feature is on.
/// </summary>
public sealed class TicketEmailFiles
{
    private readonly ILogger _logger;
    private readonly IAttachmentService _attachments;
    private readonly IMessagingAttachmentStore _attachmentStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailFiles"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="attachments">The attachments, when their feature is on.</param>
    /// <param name="attachmentStore">The files of the messages, when the channel keeps any.</param>
    public TicketEmailFiles(
        ILogger<TicketEmailFiles> logger,
        IAttachmentService attachments = null,
        IMessagingAttachmentStore attachmentStore = null)
    {
        _logger = logger;
        _attachments = attachments;
        _attachmentStore = attachmentStore;
    }

    /// <summary>
    /// Copies the e-mail's files to a ticket.
    /// </summary>
    /// <param name="message">The e-mail.</param>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="uploadedBy">Who sent them; empty for a sender the site doesn't know.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The ids of the attachments the ticket now has.</returns>
    public async Task<List<string>> CopyAsync(OmnichannelMessage message, string ticketId, PartyRef uploadedBy, CancellationToken cancellationToken = default)
    {
        var files = message.GetAttachments();

        if (files.Count == 0
            || _attachments is null
            || _attachmentStore is null)
        {
            return [];
        }

        var uploads = new List<AttachmentUpload>();

        foreach (var file in files)
        {
            var content = await _attachmentStore.ReadAsync(file.Id, cancellationToken);

            if (content is { Length: > 0 })
            {
                uploads.Add(new AttachmentUpload
                {
                    Owner = new RecordRef(TicketsConstants.RecordKind, ticketId),
                    FileName = string.IsNullOrWhiteSpace(file.FileName) ? "attachment" : file.FileName,
                    DeclaredContentType = file.ContentType,
                    Content = content,
                    UploadedBy = uploadedBy,
                });
            }
        }

        if (uploads.Count == 0)
        {
            return [];
        }

        var result = await _attachments.AddAsync(uploads, cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning("Some files of an e-mail were not kept on ticket '{TicketId}': {Errors}", ticketId.SanitizeLogValue(), string.Join("; ", result.Errors).SanitizeLogValue());
        }

        return result.Attachments.Select(attachment => attachment.ItemId).ToList();
    }
}
