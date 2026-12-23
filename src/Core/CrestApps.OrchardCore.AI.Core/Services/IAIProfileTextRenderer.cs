namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Renders the Liquid that the author of an AI profile writes: its instructions, its opening message and its prompt
/// template. Whoever may edit a profile need not hold <c>Manage Liquid templates</c>, so the text reads only the values
/// it is given, never the site's users, content or queries.
/// </summary>
public interface IAIProfileTextRenderer
{
    /// <summary>
    /// Renders a text.
    /// </summary>
    /// <param name="text">The text as the author wrote it.</param>
    /// <param name="models">The values it may read, by name.</param>
    /// <returns>
    /// The rendered text, or <see langword="null"/> when it can't be rendered: it isn't valid Liquid, or it uses a
    /// filter that isn't available. The reason is logged.
    /// </returns>
    Task<string> RenderAsync(string text, IReadOnlyDictionary<string, object> models);
}
