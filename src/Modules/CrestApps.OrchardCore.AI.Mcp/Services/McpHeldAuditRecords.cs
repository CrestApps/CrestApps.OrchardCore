using System.Collections.Concurrent;
using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.AuditTrail.Models;
using YesSql;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// The AI tool audit records of one MCP request, and the Audit Trail events about what it committed, held until its work is
/// stored or undone. They are written in scopes of their own, so a call that was refused or failed is still recorded when its
/// work is undone.
/// </summary>
/// <remarks>
/// They are not saved with the work of the request instead: a tool that cancels its session, such as one that refunded a
/// payment and could not update the order, and says so in its answer would leave no event.
/// </remarks>
internal sealed class McpHeldAuditRecords
{
    /// <summary>
    /// The reason added to a call that was done, but whose request failed after it.
    /// </summary>
    public const string RequestFailedReason = "request_failed";

    private readonly ConcurrentQueue<HeldRecord> _records = new();
    private readonly List<AuditTrailEvent> _events = [];

    /// <summary>
    /// Holds a record.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="caller">Who the call was running for when it was recorded, which the audit sink reads.</param>
    public void Add(AIToolAuditRecord record, ClaimsPrincipal caller)
        => _records.Enqueue(new HeldRecord(record, caller));

    /// <summary>
    /// Holds an event that a module recorded itself about something the request has committed.
    /// </summary>
    /// <param name="auditTrailEvent">The event.</param>
    public void Add(AuditTrailEvent auditTrailEvent)
        => _events.Add(auditTrailEvent);

    /// <summary>
    /// Lets go of an event that a commit of the request has stored.
    /// </summary>
    /// <param name="auditTrailEvent">The event.</param>
    public void Remove(AuditTrailEvent auditTrailEvent)
        => _events.Remove(auditTrailEvent);

    /// <summary>
    /// Says on each call that was done that its request failed after it, so its changes were undone or could not be stored.
    /// The call stays recorded as done: what it committed itself, or did outside the database, was not undone.
    /// </summary>
    public void MarkRequestAsFailed()
    {
        foreach (var (record, _) in _records)
        {
            if (record.Outcome == AIToolAuditOutcome.Succeeded)
            {
                record.Reason = RequestFailedReason;
            }
        }
    }

    /// <summary>
    /// Writes the events as they were recorded, and the records to the audit sink, each for the caller it was recorded for.
    /// One that can't be written is logged, as when a tool is audited outside a request, and does not keep the others from
    /// being written.
    /// </summary>
    /// <param name="runInScope">Runs the write of one record in a new scope that holds no records.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>A task.</returns>
    public async Task WriteAsync(Func<Func<IServiceProvider, Task>, Task> runInScope, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(runInScope);
        ArgumentNullException.ThrowIfNull(logger);

        foreach (var auditTrailEvent in _events)
        {
            try
            {
                await runInScope(services => services.GetRequiredService<ISession>().SaveAsync(auditTrailEvent, collection: AuditTrailEvent.Collection));
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The Audit Trail event '{EventName}' of an MCP request could not be stored.", auditTrailEvent.Name.SanitizeLogValue());
            }
        }

        _events.Clear();

        while (_records.TryDequeue(out var held))
        {
            try
            {
                await runInScope(async services =>
                {
                    using (services.GetRequiredService<IUserAccessor>().BeginScope(held.Caller))
                    {
                        await services.GetRequiredService<IAIToolAuditSink>().RecordAsync(held.Record);
                    }
                });
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "The call {CallId} of the AI tool '{ToolName}' by '{CallerName}' ({CallerId}), which ended as {Outcome}, could not be recorded.",
                    held.Record.CallId.SanitizeLogValue(),
                    held.Record.ToolName.SanitizeLogValue(),
                    held.Record.CallerName.SanitizeLogValue(),
                    held.Record.CallerId.SanitizeLogValue(),
                    held.Record.Outcome);
            }
        }
    }

    private sealed record HeldRecord(AIToolAuditRecord Record, ClaimsPrincipal Caller);
}
