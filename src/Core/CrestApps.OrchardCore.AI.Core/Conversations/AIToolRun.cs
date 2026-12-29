namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// One time a tool ran for a conversation: what the model asked it and what it returned.
/// </summary>
public sealed class AIToolRun
{
    /// <summary>
    /// Gets or sets the tool's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the arguments the model called the tool with, as JSON.
    /// </summary>
    public string Arguments { get; set; }

    /// <summary>
    /// Gets or sets what the tool returned, as the model read it.
    /// </summary>
    public string Result { get; set; }
}
