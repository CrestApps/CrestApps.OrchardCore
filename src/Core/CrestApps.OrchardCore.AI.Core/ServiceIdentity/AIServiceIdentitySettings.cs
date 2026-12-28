namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Who work without a person runs as: post-session tasks of an AI profile or a template, the AI tools of a workflow
/// task, or the settings key of the MCP server or the A2A host.
/// </summary>
public sealed class AIServiceIdentitySettings
{
    /// <summary>
    /// Gets or sets the role the work acts as, or <see langword="null"/> for a visitor, the default.
    /// </summary>
    public string RoleName { get; set; }
}
