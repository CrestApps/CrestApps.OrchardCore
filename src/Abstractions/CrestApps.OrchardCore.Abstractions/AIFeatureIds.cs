namespace CrestApps.OrchardCore;

/// <summary>
/// The ids of the AI feature and the Orchard Core AI Agent feature, the one place every module reads them from, such as
/// the startup that registers a module's AI tools. They live here, not in <c>CrestApps.OrchardCore.AI.Core</c>, because
/// most modules don't reference AI.Core. The other AI feature ids stay in <c>AIConstants.Feature</c>.
/// </summary>
public static class AIFeatureIds
{
    /// <summary>
    /// The AI feature, <c>CrestApps.OrchardCore.AI</c>.
    /// </summary>
    public const string Area = "CrestApps.OrchardCore.AI";

    /// <summary>
    /// The Orchard Core AI Agent feature, <c>CrestApps.OrchardCore.AI.Agent</c>. A module's AI tools and agents need it,
    /// with the module's own feature, so they appear only while both are on.
    /// </summary>
    public const string Agent = "CrestApps.OrchardCore.AI.Agent";

    /// <summary>
    /// The AI Prompt Templates feature, <c>CrestApps.OrchardCore.AI.Prompting</c>. It finds the prompt templates of every
    /// module (<c>Templates/Prompts/*.md</c>), so a feature that renders its own templates depends on it.
    /// </summary>
    public const string Prompting = "CrestApps.OrchardCore.AI.Prompting";
}
