using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// Records what happened to a child tenant in the activity log, then tells the observers.
/// </summary>
public sealed class ChildTenantActivityRecorder
{
    private readonly HierarchyAuditLog _auditLog;
    private readonly IEnumerable<IChildTenantObserver> _observers;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantActivityRecorder"/> class.
    /// </summary>
    /// <param name="auditLog">The hierarchy activity log.</param>
    /// <param name="observers">The observers of child tenants.</param>
    /// <param name="logger">The logger.</param>
    public ChildTenantActivityRecorder(
        HierarchyAuditLog auditLog,
        IEnumerable<IChildTenantObserver> observers,
        ILogger<ChildTenantActivityRecorder> logger)
    {
        _auditLog = auditLog;
        _observers = observers;
        _logger = logger;
    }

    /// <summary>
    /// Records an event of a child tenant for an actor.
    /// </summary>
    /// <param name="name">The name of the event, one of <see cref="HierarchyAuditEventNames"/>.</param>
    /// <param name="entry">The registry entry, or <see langword="null"/>.</param>
    /// <param name="details">What to say about the event, or <see langword="null"/>.</param>
    /// <param name="actor">Who caused the event.</param>
    public async Task RecordAsync(string name, ChildTenantEntry entry, string details, HierarchyActor actor)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(actor);

        await _auditLog.RecordAsync(new HierarchyAuditEvent
        {
            Name = name,
            ChildEntryId = entry?.EntryId,
            ChildDisplayName = entry?.DisplayName,
            UserId = actor.UserId,
            UserName = actor.UserName,
            IpAddress = actor.IpAddress,
            Details = details,
        });

        if (entry is not null && GetNotification(name) is { } notify)
        {
            await NotifyAsync(name, entry, notify);
        }
    }

    private static Func<IChildTenantObserver, ChildTenantEntry, Task> GetNotification(string name)
        => name switch
        {
            HierarchyAuditEventNames.SetupSucceeded => static (observer, entry) => observer.CreatedAsync(entry),
            HierarchyAuditEventNames.SetupFailed => static (observer, entry) => observer.FailedAsync(entry),
            HierarchyAuditEventNames.Suspended => static (observer, entry) => observer.SuspendedAsync(entry),
            HierarchyAuditEventNames.Resumed => static (observer, entry) => observer.ResumedAsync(entry),
            HierarchyAuditEventNames.Removed => static (observer, entry) => observer.RemovedAsync(entry),
            _ => null,
        };

    private async Task NotifyAsync(string name, ChildTenantEntry entry, Func<IChildTenantObserver, ChildTenantEntry, Task> notify)
    {
        foreach (var observer in _observers)
        {
            try
            {
                await notify(observer, entry);
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                // The message of an exception can carry a connection string, so it is logged without its secrets.
                _logger.LogError(
                    "The observer '{Observer}' failed on the event '{Event}' of child tenant '{ChildEntryId}': {Error}",
                    observer.GetType().Name,
                    name,
                    entry.EntryId,
                    SecretRedactor.Describe(ex));
            }
        }
    }
}
