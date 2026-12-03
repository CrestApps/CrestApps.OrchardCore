namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// The shapes that render AI chat, for which <see cref="ChatImageContentSecurityPolicyShapeEvents"/> sends the image
/// policy. Each module that renders chat adds its own shape types, and the content types whose displayed item renders
/// it, such as a chat widget.
/// </summary>
public sealed class ChatImageContentSecurityPolicyShapeOptions
{
    /// <summary>
    /// Gets the shape types that render chat, such as <c>AIChatSessionChat</c>.
    /// </summary>
    public ISet<string> ShapeTypes { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the content types whose item renders chat when it is displayed (its <c>Detail</c> display, a widget's
    /// included), such as the AI chat widget.
    /// </summary>
    public ISet<string> ContentTypes { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
