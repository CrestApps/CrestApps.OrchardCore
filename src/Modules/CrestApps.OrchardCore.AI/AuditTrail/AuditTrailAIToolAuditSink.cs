using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.AI.AuditTrail;

/// <summary>
/// Writes each AI tool audit record to the log, as CrestApps.Core's default sink does, and to the Audit Trail under the
/// "AI tools" category, where each event can be turned off.
/// </summary>
internal sealed class AuditTrailAIToolAuditSink : IAIToolAuditSink
{
    // The lengths of the Audit Trail index columns: a longer value fails the whole commit on SQL Server, PostgreSQL and
    // strict MySQL, which would lose the record and roll back the work of the request.
    internal const int MaxCorrelationIdLength = 26;

    internal const int MaxUserNameLength = 255;

    private readonly LoggingAIToolAuditSink _loggingSink;
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IOptionsMonitor<AIToolAuditOptions> _options;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditTrailAIToolAuditSink"/> class.
    /// </summary>
    /// <param name="loggingSink">The sink that writes to the log.</param>
    /// <param name="auditTrailManager">The Audit Trail manager.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="options">The audit options.</param>
    /// <param name="services">The services of the scope, to read the caller as Orchard Core sees it.</param>
    public AuditTrailAIToolAuditSink(
        LoggingAIToolAuditSink loggingSink,
        IAuditTrailManager auditTrailManager,
        IHttpContextAccessor httpContextAccessor,
        IOptionsMonitor<AIToolAuditOptions> options,
        IServiceProvider services)
    {
        _loggingSink = loggingSink;
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
        _options = options;
        _services = services;
    }

    /// <inheritdoc/>
    public async Task RecordAsync(AIToolAuditRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        // CrestApps.Core reads the caller from the user accessor without Orchard Core's view of it, so an API key or an
        // OpenID application would be recorded as a person.
        record.CallerTrust = GetCallerTrust(record, AIToolCallerPrincipal.Get(_services));

        await _loggingSink.RecordAsync(record, cancellationToken);

        var userId = GetUserId(record, _httpContextAccessor.HttpContext?.User);

        await _auditTrailManager.RecordEventAsync(new AuditTrailContext<AIToolAuditData>(
            GetEventName(record.Outcome),
            AIToolsAuditTrailEvents.CategoryName,
            GetCorrelationId(record),
            userId,
            GetUserName(record),
            CreateData(record, _options.CurrentValue.LogArgumentValues)));
    }

    /// <summary>
    /// Gets the id that ties the record to its conversation: the profile, the session or the interaction, whichever is
    /// known and fits the index column. The tool name stays in the event's data: many names are longer than the column.
    /// </summary>
    internal static string GetCorrelationId(AIToolAuditRecord record)
        => new[] { record.ProfileId, record.SessionId, record.InteractionId }
            .FirstOrDefault(id => !string.IsNullOrEmpty(id) && id.Length <= MaxCorrelationIdLength);

    internal static string GetUserName(AIToolAuditRecord record)
        => record.CallerName is { Length: > MaxUserNameLength } name ? name[..MaxUserNameLength] : record.CallerName;

    /// <summary>
    /// Creates the data an event keeps.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="withArgumentValues">Whether the (redacted) argument values are kept.</param>
    /// <returns>The data.</returns>
    internal static AIToolAuditData CreateData(AIToolAuditRecord record, bool withArgumentValues)
        => new()
        {
            ToolName = record.ToolName,
            SubjectType = record.SubjectType.ToString(),
            Kind = record.Kind.ToString(),
            Outcome = record.Outcome.ToString(),
            Reason = record.Reason,
            CallerTrust = record.CallerTrust.ToString(),
            CallerName = record.CallerName,
            Path = record.Path,
            ProfileId = record.ProfileId,
            InteractionId = record.InteractionId,
            SessionId = record.SessionId,
            ArgumentNames = record.Arguments?.Keys.ToList() ?? [],
            Arguments = withArgumentValues && record.Arguments is { Count: > 0 }
                ? new Dictionary<string, string>(record.Arguments)
                : null,
            DeniedTools = record.DeniedTools?.ToList() ?? [],
            DeniedToolReasons = record.DeniedToolReasons is { Count: > 0 } reasons ? new Dictionary<string, string>(reasons) : null,
            DeniedToolCount = record.DeniedToolCount,
            Approval = record.Approval.ToString(),
            Approver = record.Approver,
            CallId = record.CallId,
            CallerId = record.CallerId,
            TraceId = record.TraceId,
            EntryPath = record.EntryPath,
        };

    /// <summary>
    /// Gets the trust of a record's caller as Orchard Core sees it: a caller recorded as a user that is an API key, a host
    /// key or an OpenID application without a user (<see cref="AIToolCallerPrincipal.IsApplication"/>) is a service.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="caller">The caller of the scope, or <see langword="null"/>.</param>
    /// <returns>The trust to record.</returns>
    internal static AIToolCallerTrust GetCallerTrust(AIToolAuditRecord record, ClaimsPrincipal caller)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.CallerTrust != AIToolCallerTrust.User ||
            caller?.Identity?.IsAuthenticated != true ||
            !string.Equals(caller.Identity.Name, record.CallerName, StringComparison.Ordinal))
        {
            return record.CallerTrust;
        }

        return AIToolCallerPrincipal.GetCaller(caller).Trust;
    }

    /// <summary>
    /// Gets the id of the user the gate checked, only when the record's caller is a user and is the person of the request:
    /// a call made under the site's service identity, by an MCP key or by a background job is not the request's user. The
    /// caller's trust and name are kept in the event's data either way.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="requestUser">The user of the request, or <see langword="null"/>.</param>
    /// <returns>The user id, or <see langword="null"/>.</returns>
    internal static string GetUserId(AIToolAuditRecord record, ClaimsPrincipal requestUser)
    {
        // Only a person has a user id in the Audit Trail: an application's client id is not a user's.
        if (record.CallerTrust != AIToolCallerTrust.User)
        {
            return null;
        }

        // CrestApps.Core records the caller's own id, which holds also when the call runs outside the request's user,
        // such as a person's chat answered later.
        if (!string.IsNullOrEmpty(record.CallerId))
        {
            return record.CallerId;
        }

        if (string.IsNullOrEmpty(record.CallerName) ||
            requestUser?.Identity?.IsAuthenticated != true ||
            !string.Equals(requestUser.Identity.Name, record.CallerName, StringComparison.Ordinal))
        {
            return null;
        }

        return requestUser.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    /// <summary>
    /// Gets the Audit Trail event of an outcome.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The name of the event.</returns>
    internal static string GetEventName(AIToolAuditOutcome outcome)
        => outcome switch
        {
            AIToolAuditOutcome.Failed => AIToolsAuditTrailEvents.Failed,
            AIToolAuditOutcome.Denied => AIToolsAuditTrailEvents.Refused,
            AIToolAuditOutcome.NotOffered => AIToolsAuditTrailEvents.NotOffered,
            _ => AIToolsAuditTrailEvents.Called,
        };
}
