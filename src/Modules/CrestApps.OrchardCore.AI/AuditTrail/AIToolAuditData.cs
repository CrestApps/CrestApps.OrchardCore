namespace CrestApps.OrchardCore.AI.AuditTrail;

/// <summary>
/// What an "AI tools" Audit Trail event keeps about a tool call, a refusal or the tools not offered. Secrets are
/// already redacted by CrestApps.Core; argument values are kept only when AIToolAuditOptions.LogArgumentValues is on.
/// </summary>
public sealed class AIToolAuditData
{
    /// <summary>
    /// Gets or sets the name of the tool.
    /// </summary>
    public string ToolName { get; set; }

    /// <summary>
    /// Gets or sets what the tool is: a tool, a tool instance, a remote MCP tool, an A2A agent or an agent.
    /// </summary>
    public string SubjectType { get; set; }

    /// <summary>
    /// Gets or sets what the tool does.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets how the call ended.
    /// </summary>
    public string Outcome { get; set; }

    /// <summary>
    /// Gets or sets why the call was refused or failed.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets who the caller was: a signed-in user, a visitor, an API client or the site itself.
    /// </summary>
    public string CallerTrust { get; set; }

    /// <summary>
    /// Gets or sets the name of the caller.
    /// </summary>
    public string CallerName { get; set; }

    /// <summary>
    /// Gets or sets the path the call came through, such as a chat, the MCP server or a workflow.
    /// </summary>
    public string Path { get; set; }

    /// <summary>
    /// Gets or sets the profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the chat interaction.
    /// </summary>
    public string InteractionId { get; set; }

    /// <summary>
    /// Gets or sets the session.
    /// </summary>
    public string SessionId { get; set; }

    /// <summary>
    /// Gets or sets the names of the arguments the tool was called with.
    /// </summary>
    public IList<string> ArgumentNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the argument values, redacted, or <see langword="null"/> unless argument values are logged.
    /// </summary>
    public IDictionary<string, string> Arguments { get; set; }

    /// <summary>
    /// Gets or sets the tools not offered.
    /// </summary>
    public IList<string> DeniedTools { get; set; } = [];

    /// <summary>
    /// Gets or sets why each tool was not offered, by tool name, such as <c>not_allowed</c> or <c>offer_error</c>.
    /// </summary>
    public IDictionary<string, string> DeniedToolReasons { get; set; }

    /// <summary>
    /// Gets or sets how many tools were not offered, which may be more than <see cref="DeniedTools"/> names.
    /// </summary>
    public int DeniedToolCount { get; set; }

    /// <summary>
    /// Gets or sets who let the call run or decided against it: <c>NotRequired</c>, <c>Person</c> or <c>Policy</c>.
    /// </summary>
    public string Approval { get; set; }

    /// <summary>
    /// Gets or sets the person who answered the approval, when a person did.
    /// </summary>
    public string Approver { get; set; }

    /// <summary>
    /// Gets or sets the id the model gave the call.
    /// </summary>
    public string CallId { get; set; }

    /// <summary>
    /// Gets or sets the caller's stable id, or <see langword="null"/> for a visitor.
    /// </summary>
    public string CallerId { get; set; }

    /// <summary>
    /// Gets or sets the trace id of the request, to find it in the logs and traces.
    /// </summary>
    public string TraceId { get; set; }

    /// <summary>
    /// Gets or sets the protocol the request came in by, such as <c>mcp</c>, when the call ran on another path.
    /// </summary>
    public string EntryPath { get; set; }
}
