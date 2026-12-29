using System.Text;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// Opens one ticket per open alert key: a repeat of an open alert counts an occurrence; a clear closes the alert and,
/// when the connection says so, solves its ticket. Alerts of organizations nobody mapped go to the triage desk.
/// </summary>
public sealed class DefaultRmmAlertService : IRmmAlertService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly RmmAlertStore _alerts;
    private readonly RmmAccountMappingStore _mappings;
    private readonly RmmDeviceStore _devices;
    private readonly ITicketService _tickets;
    private readonly IContentManager _contentManager;
    private readonly ICatalog<TicketStatus> _statuses;
    private readonly IDistributedLock _distributedLock;
    private readonly IEnumerable<IRmmObserver> _observers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultRmmAlertService"/> class.
    /// </summary>
    public DefaultRmmAlertService(
        RmmAlertStore alerts,
        RmmAccountMappingStore mappings,
        RmmDeviceStore devices,
        ITicketService tickets,
        IContentManager contentManager,
        ICatalog<TicketStatus> statuses,
        IDistributedLock distributedLock,
        IEnumerable<IRmmObserver> observers,
        IClock clock,
        ILogger<DefaultRmmAlertService> logger,
        IStringLocalizer<DefaultRmmAlertService> stringLocalizer)
    {
        _alerts = alerts;
        _mappings = mappings;
        _devices = devices;
        _tickets = tickets;
        _contentManager = contentManager;
        _statuses = statuses;
        _distributedLock = distributedLock;
        _observers = observers;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<RmmAlertResult> HandleAsync(RmmConnection connection, RmmAlertEvent alert, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(alert);

        if (!connection.Enabled || string.IsNullOrWhiteSpace(alert.AlertKey))
        {
            return new RmmAlertResult(RmmAlertOutcome.Ignored, null);
        }

        var key = alert.AlertKey.Trim();

        // One handler at a time per alert key, so two deliveries of the same alert never open two tickets.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"RMM_ALERT_{connection.ItemId}_{key}", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new RmmAlertResult(RmmAlertOutcome.Failed, null, S["The alert {0} is being handled by another delivery.", key]);
        }

        await using (locker)
        {
            var now = _clock.UtcNow;
            var open = await _alerts.FindOpenAsync(connection.ItemId, key, cancellationToken);

            if (alert.Cleared)
            {
                return open is null
                    ? new RmmAlertResult(RmmAlertOutcome.Ignored, null)
                    : await ClearAsync(connection, open, now, cancellationToken);
            }

            if (open is not null)
            {
                open.Occurrences++;
                open.LastSeenUtc = now;
                open.Message = alert.Message ?? open.Message;
                await _alerts.UpdateAsync(open, cancellationToken);

                return new RmmAlertResult(RmmAlertOutcome.Repeated, open);
            }

            return await RaiseAsync(connection, key, alert, now, cancellationToken);
        }
    }

    private async Task<RmmAlertResult> RaiseAsync(RmmConnection connection, string key, RmmAlertEvent alert, DateTime now, CancellationToken cancellationToken)
    {
        // A tool that names only the device: its organization and name come from the last device sync.
        if ((string.IsNullOrEmpty(alert.ExternalOrganizationId) || string.IsNullOrEmpty(alert.DeviceName))
            && await _devices.FindAsync(connection.ItemId, alert.ExternalDeviceId, cancellationToken) is { } device)
        {
            alert.ExternalOrganizationId ??= device.ExternalOrganizationId;
            alert.DeviceName ??= device.Name;
        }

        var mapping = await _mappings.FindAsync(connection.ItemId, alert.ExternalOrganizationId, cancellationToken);

        // Nobody mapped the organization: the ticket goes to the triage desk, without an account.
        var deskId = mapping is null ? connection.TriageDeskId : mapping.DeskId ?? connection.DeskId ?? connection.TriageDeskId;
        var record = new RmmAlert
        {
            ItemId = IdGenerator.GenerateId(),
            ConnectionId = connection.ItemId,
            AlertKey = key,
            Status = RmmAlertStatus.Open,
            ExternalDeviceId = alert.ExternalDeviceId,
            DeviceName = alert.DeviceName,
            ExternalOrganizationId = alert.ExternalOrganizationId,
            AccountId = mapping?.AccountId,
            Severity = alert.Severity,
            Title = string.IsNullOrWhiteSpace(alert.Title) ? S["Alert on {0}", alert.DeviceName ?? alert.ExternalDeviceId ?? key].Value : alert.Title.Trim(),
            Message = alert.Message,
            RaisedUtc = alert.OccurredUtc ?? now,
            LastSeenUtc = now,
        };

        // The alert is saved with its ticket, in the ticket's own commit: when the site stops right after it, the tool's next
        // delivery of the alert finds it open instead of opening a second ticket.
        var ticket = await _contentManager.NewAsync(TicketsConstants.DefaultContentType);

        record.TicketId = ticket.ContentItemId;
        await _alerts.CreateAsync(record, cancellationToken);

        var result = await _tickets.CreateAsync(new TicketCreateRequest
        {
            Ticket = ticket,
            Subject = Subject(record),
            Body = Body(connection, record, mapping is null),
            DeskId = deskId,
            AccountId = mapping?.AccountId,
            Channel = RmmConstants.TicketChannel,
        }, cancellationToken);

        if (!result.Succeeded)
        {
            // Nothing was committed: the alert goes, and the next delivery tries again.
            await _alerts.DeleteAsync(record, cancellationToken);

            _logger.LogWarning("An RMM alert of connection {Connection} could not open a ticket: {Errors}", connection.ItemId, string.Join(" ", result.Errors));

            return new RmmAlertResult(RmmAlertOutcome.Failed, null, string.Join(" ", result.Errors));
        }

        foreach (var observer in _observers)
        {
            await observer.AlertRaisedAsync(record, cancellationToken);
        }

        return new RmmAlertResult(RmmAlertOutcome.Created, record);
    }

    private async Task<RmmAlertResult> ClearAsync(RmmConnection connection, RmmAlert alert, DateTime now, CancellationToken cancellationToken)
    {
        var resolved = false;

        if (connection.AutoResolve && !string.IsNullOrEmpty(alert.TicketId))
        {
            resolved = await SolveAsync(alert, cancellationToken);

            // Changing the ticket commits the session, which forgets the alert it read: saving that copy would insert
            // the alert again, so it is read anew.
            alert = await _alerts.FindByIdAsync(alert.ItemId, cancellationToken) ?? alert;
        }

        alert.Status = RmmAlertStatus.Cleared;
        alert.ClearedUtc = now;
        alert.LastSeenUtc = now;
        alert.Resolved = resolved;

        await _alerts.UpdateAsync(alert, cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.AlertClearedAsync(alert, cancellationToken);
        }

        return new RmmAlertResult(RmmAlertOutcome.Cleared, alert);
    }

    // Solves the ticket with the first Solved status, unless a person already solved or closed it.
    private async Task<bool> SolveAsync(RmmAlert alert, CancellationToken cancellationToken)
    {
        if (await _tickets.GetAsync(alert.TicketId) is not { } ticket
            || (ticket.TryGet<TicketPart>(out var part) && part.StatusCategory is TicketStatusCategory.Solved or TicketStatusCategory.Closed))
        {
            return false;
        }

        var solved = (await _statuses.GetAllAsync(cancellationToken))
            .Where(status => status.Category == TicketStatusCategory.Solved)
            .OrderBy(status => status.Order)
            .FirstOrDefault();

        if (solved is null)
        {
            return false;
        }

        var result = await _tickets.UpdateAsync(alert.TicketId, new TicketUpdate
        {
            StatusId = solved.ItemId,
            Reason = S["The RMM alert cleared."],
        }, TicketActor.Site, cancellationToken);

        return result.Succeeded;
    }

    private static string Subject(RmmAlert alert)
    {
        var subject = string.IsNullOrEmpty(alert.DeviceName) ? alert.Title : $"{alert.Title} ({alert.DeviceName})";

        return subject.Length > 200 ? subject[..200] : subject;
    }

    private string Body(RmmConnection connection, RmmAlert alert, bool unmapped)
    {
        var body = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(alert.Message))
        {
            body.AppendLine(alert.Message.Trim()).AppendLine();
        }

        body.AppendLine(S["Connection: {0}", connection.Name]);

        if (!string.IsNullOrEmpty(alert.Severity))
        {
            body.AppendLine(S["Severity: {0}", alert.Severity]);
        }

        if (!string.IsNullOrEmpty(alert.DeviceName ?? alert.ExternalDeviceId))
        {
            body.AppendLine(S["Device: {0}", alert.DeviceName ?? alert.ExternalDeviceId]);
        }

        if (unmapped)
        {
            body.AppendLine().AppendLine(S["The device's organization ({0}) is not mapped to an account. Map it in the connection's account mappings.", alert.ExternalOrganizationId ?? "-"]);
        }

        return body.ToString().Trim();
    }
}
