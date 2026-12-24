using CrestApps.Core.AI.Tooling;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.AI.AuditTrail;

/// <summary>
/// Records each change to who may use an AI tool in the Audit Trail, and in the log.
/// </summary>
internal sealed class AuditTrailAIToolAccessChangeSink : IAIToolAccessChangeSink
{
    private readonly LoggingAIToolAccessChangeSink _loggingSink;
    private readonly IAuditTrailManager _auditTrailManager;

    public AuditTrailAIToolAccessChangeSink(
        LoggingAIToolAccessChangeSink loggingSink,
        IAuditTrailManager auditTrailManager)
    {
        _loggingSink = loggingSink;
        _auditTrailManager = auditTrailManager;
    }

    public async Task RecordAsync(AIToolAccessChangeRecord change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        await _loggingSink.RecordAsync(change, cancellationToken);

        await _auditTrailManager.RecordEventAsync(new AuditTrailContext<AIToolAccessChangeData>(
            AIToolsAuditTrailEvents.AccessChanged,
            AIToolsAuditTrailEvents.CategoryName,
            change.ResourceId is { Length: > 0 and <= AuditTrailAIToolAuditSink.MaxCorrelationIdLength } id ? id : null,
            change.ChangedById,
            change.ChangedBy is { Length: > AuditTrailAIToolAuditSink.MaxUserNameLength } name ? name[..AuditTrailAIToolAuditSink.MaxUserNameLength] : change.ChangedBy,
            CreateData(change)));
    }

    internal static AIToolAccessChangeData CreateData(AIToolAccessChangeRecord change)
        => new()
        {
            ResourceType = change.ResourceType,
            ResourceId = change.ResourceId,
            ResourceName = change.ResourceName,
            Setting = change.Setting,
            Action = change.Change,
            Before = change.Before,
            After = change.After,
            Loosened = change.Loosened,
        };
}

/// <summary>
/// The data of an "AI tool access changed" Audit Trail event.
/// </summary>
public sealed class AIToolAccessChangeData
{
    /// <summary>
    /// Gets or sets the type of record changed.
    /// </summary>
    public string ResourceType { get; set; }

    /// <summary>
    /// Gets or sets the record's ID, or the settings' name.
    /// </summary>
    public string ResourceId { get; set; }

    /// <summary>
    /// Gets or sets the record's name.
    /// </summary>
    public string ResourceName { get; set; }

    /// <summary>
    /// Gets or sets what changed.
    /// </summary>
    public string Setting { get; set; }

    /// <summary>
    /// Gets or sets whether the setting was added, changed or removed.
    /// </summary>
    public string Action { get; set; }

    /// <summary>
    /// Gets or sets the setting before, as JSON.
    /// </summary>
    public string Before { get; set; }

    /// <summary>
    /// Gets or sets the setting after, as JSON.
    /// </summary>
    public string After { get; set; }

    /// <summary>
    /// Gets or sets whether the change lets in more.
    /// </summary>
    public bool Loosened { get; set; }
}
