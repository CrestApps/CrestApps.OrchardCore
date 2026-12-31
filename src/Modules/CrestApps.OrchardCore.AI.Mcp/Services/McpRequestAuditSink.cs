using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Support;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// Holds the AI tool audit records of an MCP request until its work is stored or undone (<see cref="McpHeldAuditRecords"/>),
/// and hands every other record to the sink it wraps.
/// </summary>
/// <remarks>
/// A record can't be stored in a scope of its own while the request still works: on SQLite it would wait for the open
/// transaction of the request. The log says at once who called what, so a call is not lost when the site stops before that.
/// </remarks>
internal sealed class McpRequestAuditSink : IAIToolAuditSink
{
    private readonly IAIToolAuditSink _inner;
    private readonly IUserAccessor _userAccessor;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpRequestAuditSink"/> class.
    /// </summary>
    /// <param name="inner">The sink that writes the records.</param>
    /// <param name="userAccessor">The user accessor, for who the call runs for when it is recorded.</param>
    /// <param name="logger">The logger.</param>
    public McpRequestAuditSink(
        IAIToolAuditSink inner,
        IUserAccessor userAccessor,
        ILogger<McpRequestAuditSink> logger)
    {
        _inner = inner;
        _userAccessor = userAccessor;
        _logger = logger;
    }

    /// <inheritdoc/>
    public Task RecordAsync(AIToolAuditRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (ShellScope.GetFeature<McpHeldAuditRecords>() is not { } heldRecords)
        {
            return _inner.RecordAsync(record, cancellationToken);
        }

        // The tools that were not offered are no call, and the wrapped sink logs them for debugging only.
        if (record.Outcome != AIToolAuditOutcome.NotOffered && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "The call {CallId} of the AI tool '{ToolName}' by '{CallerName}' ({CallerId}) in an MCP request ended as {Outcome}. It is recorded when the request ends.",
                record.CallId.SanitizeLogValue(),
                record.ToolName.SanitizeLogValue(),
                record.CallerName.SanitizeLogValue(),
                record.CallerId.SanitizeLogValue(),
                record.Outcome);
        }

        heldRecords.Add(record, _userAccessor.User);

        return Task.CompletedTask;
    }
}
