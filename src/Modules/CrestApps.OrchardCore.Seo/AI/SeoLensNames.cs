using CrestApps.OrchardCore.Seo.Audits;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// The ids and definitions of the lenses, as the AI tools write and read them.
/// </summary>
internal static class SeoLensNames
{
    /// <summary>
    /// What each lens measures, for the agent.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Definitions = new Dictionary<string, string>
    {
        ["seo"] = "Search engine optimization: ranking in search results.",
        ["aeo"] = "Answer engine optimization: being the direct answer, such as a featured snippet or a voice answer.",
        ["geo"] = "Generative engine optimization: being cited in AI answers, such as ChatGPT search or Perplexity.",
        ["aio"] = "AI Overviews optimization: appearing in the AI summaries of search engines.",
        ["llmo"] = "Large language model optimization: being understood and described correctly by AI models.",
    };

    /// <summary>
    /// Gets a lens's id.
    /// </summary>
    /// <param name="lens">The lens.</param>
    /// <returns>The id, such as <c>geo</c>.</returns>
    public static string Id(SeoLens lens)
        => lens.ToString().ToLowerInvariant();

    /// <summary>
    /// Gets the ids of the lenses in a set.
    /// </summary>
    /// <param name="lenses">The set.</param>
    /// <returns>The ids.</returns>
    public static IList<string> Ids(SeoLens lenses)
        => SeoScoring.Lenses.Where(lens => (lenses & lens) != 0).Select(Id).ToList();

    /// <summary>
    /// Reads a lens id.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <param name="lens">The lens.</param>
    /// <returns><see langword="true"/> when the id names a lens.</returns>
    public static bool TryParse(string id, out SeoLens lens)
    {
        lens = SeoLens.None;

        return !string.IsNullOrEmpty(id) &&
            Enum.TryParse(id, ignoreCase: true, out lens) &&
            SeoScoring.Lenses.Contains(lens);
    }
}
