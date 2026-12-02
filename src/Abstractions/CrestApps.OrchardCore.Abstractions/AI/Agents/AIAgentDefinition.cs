namespace CrestApps.OrchardCore.AI.Agents;

/// <summary>
/// A specialist AI agent that a feature adds. While the feature is on, the agent is listed, unchecked, on the
/// Capabilities tab of AI profiles, AI profile templates and Chat Interactions, and runs only where someone ticks it.
/// A role uses it only with the agent's own permission (<c>Access AI agent - {name}</c>).
/// </summary>
public sealed class AIAgentDefinition
{
    /// <summary>
    /// The largest number of tools an agent carries, so it always sees all of them.
    /// </summary>
    public const int MaxToolCount = 20;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentDefinition"/> class.
    /// </summary>
    /// <param name="name">The technical name of the agent.</param>
    public AIAgentDefinition(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = name;
    }

    /// <summary>
    /// Gets the technical name of the agent, such as <c>content-agent</c>. The model calls the agent by this name and
    /// the agent's permission is named after it, so it never changes: letters, digits, <c>-</c> and <c>_</c> only.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets or sets the name people see, such as "Content Agent".
    /// </summary>
    public string DisplayText { get; set; }

    /// <summary>
    /// Gets or sets what the agent does and when to hand it a job. The assistant reads it to choose the agent, and the
    /// Capabilities tab shows it. An agent without a description is not listed.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the agent's own instructions: how it goes about its jobs with its tools.
    /// </summary>
    public string Instructions { get; set; }

    /// <summary>
    /// Gets the names of the agent's tools, at most <see cref="MaxToolCount"/>. A tool whose feature is off is not
    /// registered, so the agent simply doesn't have it; an agent with none of its tools on is not listed.
    /// </summary>
    public IList<string> ToolNames { get; } = [];

    /// <summary>
    /// Gets the names of the tools, among <see cref="ToolNames"/>, that only support the agent's own tools, such as a
    /// content search other agents also carry. They don't list the agent by themselves: an agent whose own tools are all
    /// off is not listed even when a supporting tool is on.
    /// </summary>
    public IList<string> SupportingToolNames { get; } = [];

    /// <summary>
    /// Adds tools to the agent, in the order given.
    /// </summary>
    /// <param name="toolNames">The names of the tools.</param>
    /// <returns>This definition.</returns>
    public AIAgentDefinition AddTools(params string[] toolNames)
    {
        ArgumentNullException.ThrowIfNull(toolNames);

        foreach (var toolName in toolNames)
        {
            if (!string.IsNullOrWhiteSpace(toolName) && !ToolNames.Contains(toolName, StringComparer.OrdinalIgnoreCase))
            {
                ToolNames.Add(toolName);
            }
        }

        return this;
    }

    /// <summary>
    /// Adds supporting tools to the agent: tools it carries that don't list it by themselves (see
    /// <see cref="SupportingToolNames"/>).
    /// </summary>
    /// <param name="toolNames">The names of the tools.</param>
    /// <returns>This definition.</returns>
    public AIAgentDefinition AddSupportingTools(params string[] toolNames)
    {
        ArgumentNullException.ThrowIfNull(toolNames);

        AddTools(toolNames);

        foreach (var toolName in toolNames)
        {
            if (!string.IsNullOrWhiteSpace(toolName) && !SupportingToolNames.Contains(toolName, StringComparer.OrdinalIgnoreCase))
            {
                SupportingToolNames.Add(toolName);
            }
        }

        return this;
    }
}
