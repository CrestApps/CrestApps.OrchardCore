using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Timeline.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <content>
/// The ticket's links to other records.
/// </content>
public sealed partial class DefaultTicketService
{
    /// <inheritdoc/>
    public Task<TicketResult> LinkAsync(string ticketId, RecordRef record, string kind, TicketActor actor = null, CancellationToken cancellationToken = default)
    {
        if (record.IsEmpty || (record.Kind == TicketsConstants.RecordKind && record.Id == ticketId))
        {
            return Task.FromResult(Refuse(S["Choose a record to link."]));
        }

        return WithLockAsync(ticketId, actor, async ticket =>
        {
            var part = ticket.GetOrCreate<TicketPart>();
            var existing = part.Links.FirstOrDefault(link => link.Record == record);
            var previousKind = existing?.Kind;
            var changes = new List<TimelineFieldChange>();

            if (string.IsNullOrEmpty(kind))
            {
                if (existing is null)
                {
                    return new TicketResult { Ticket = ticket };
                }

                part.Links.Remove(existing);
                changes.Add(new TimelineFieldChange { Field = S["Link"], Key = TicketChangeKeys.Link, From = record.ToString(), FromValue = record.ToString() });
            }
            else if (existing is null)
            {
                part.Links.Add(new TicketLink { Record = record, Kind = kind });
                changes.Add(new TimelineFieldChange { Field = S["Link"], Key = TicketChangeKeys.Link, To = $"{kind}: {record}", ToValue = record.ToString() });
            }
            else if (existing.Kind != kind)
            {
                changes.Add(new TimelineFieldChange { Field = S["Link"], Key = TicketChangeKeys.Link, From = $"{existing.Kind}: {record}", To = $"{kind}: {record}", FromValue = record.ToString(), ToValue = record.ToString() });
                existing.Kind = kind;
            }
            else
            {
                return new TicketResult { Ticket = ticket };
            }

            await SaveAsync(ticket, part, cancellationToken);
            await MirrorLinkAsync(ticket.ContentItemId, record, previousKind, kind, cancellationToken);
            await AddEventAsync(ticket.ContentItemId, actor ?? TicketActor.Site, null, changes, cancellationToken);
            Enqueue(observer => observer.UpdatedAsync(ticket, changes, cancellationToken));

            return new TicketResult { Ticket = ticket };
        }, cancellationToken);
    }

    // A ticket's links are written to the shared record links too, in the same session (WP01-T02): a link's new kind
    // replaces its old one, and a removed link goes, unless the linked ticket holds the same link from its side.
    private async Task MirrorLinkAsync(string ticketId, RecordRef record, string previousKind, string kind, CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<IRecordLinkStore>() is not { } links)
        {
            return;
        }

        var ticket = SubjectOf(ticketId);

        if (!string.IsNullOrEmpty(previousKind)
            && !string.Equals(previousKind, kind, StringComparison.OrdinalIgnoreCase)
            && await links.FindAsync(ticket, record, previousKind, cancellationToken) is { } previous
            && !await HoldsSameLinkAsync(record, ticket, previousKind))
        {
            await links.RemoveAsync(previous, cancellationToken);
        }

        if (!string.IsNullOrEmpty(kind))
        {
            await links.AddAsync(new RecordLink { From = ticket, To = record, Kind = kind }, cancellationToken);
        }
    }

    private async Task<bool> HoldsSameLinkAsync(RecordRef record, RecordRef ticket, string kind)
    {
        if (!string.Equals(record.Kind, TicketsConstants.RecordKind, StringComparison.OrdinalIgnoreCase)
            || await _contentManager.GetAsync(record.Id, VersionOptions.Latest) is not { } other)
        {
            return false;
        }

        var inverse = _serviceProvider.GetService<IOptions<RecordLinkOptions>>()?.Value.InverseOf(kind) ?? kind;

        return other.GetOrCreate<TicketPart>().Links.Any(link => link.Record == ticket && string.Equals(link.Kind, inverse, StringComparison.OrdinalIgnoreCase));
    }
}
