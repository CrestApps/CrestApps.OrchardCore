using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.AI.AuditTrail;

/// <summary>
/// The "AI tools" category of the Audit Trail: tool calls, failed calls, refused calls and tools not offered. Each event
/// is turned on or off in the Audit Trail settings.
/// </summary>
internal sealed class AIToolsAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    /// <summary>
    /// The name of the category.
    /// </summary>
    public const string CategoryName = "AITools";

    /// <summary>
    /// A tool ran.
    /// </summary>
    public const string Called = "AIToolCalled";

    /// <summary>
    /// A tool ran and failed.
    /// </summary>
    public const string Failed = "AIToolCallFailed";

    /// <summary>
    /// A call was refused by the tool's access rule.
    /// </summary>
    public const string Refused = "AIToolCallRefused";

    /// <summary>
    /// Tools were left out of what the AI was offered, because the caller may not use them.
    /// </summary>
    public const string NotOffered = "AIToolsNotOffered";

    public const string AccessChanged = "AIToolAccessChanged";

    /// <inheritdoc/>
    public void Configure(AuditTrailOptions options)
    {
        options.For<AIToolsAuditTrailEvents>(CategoryName, S => S["AI tools"])
            .WithEvent(Called, S => S["AI tool called"], S => S["The AI called a tool, a remote MCP tool, an A2A agent or an agent, and it ran."], enableByDefault: true)
            .WithEvent(Failed, S => S["AI tool call failed"], S => S["The AI called a tool and it failed."], enableByDefault: true)
            .WithEvent(Refused, S => S["AI tool call refused"], S => S["The AI called a tool its caller may not use, and the call was refused."], enableByDefault: true)
            .WithEvent(AccessChanged, S => S["AI tool access changed"], S => S["Who may use an AI tool, an agent, a connection, a prompt or a resource changed, or remote tools were accepted, or an API key, a service role or an exposure switch changed. Records whether the change lets in more."], enableByDefault: true)
            .WithEvent(NotOffered, S => S["AI tools not offered"], S => S["Tools were left out of what the AI was offered because the caller may not use them. Recorded on every turn that leaves tools out."], enableByDefault: false);
    }
}
