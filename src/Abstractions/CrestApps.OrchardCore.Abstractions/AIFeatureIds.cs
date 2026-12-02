namespace CrestApps.OrchardCore;

/// <summary>
/// The CrestApps AI feature ids that modules without a reference to <c>CrestApps.OrchardCore.AI.Core</c> require, such as
/// the startup that registers a module's AI tools, so a feature id is never repeated as a string literal. Code that
/// references <c>CrestApps.OrchardCore.AI.Core</c> uses <c>AIConstants.Feature</c> instead.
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
}
