namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// The goals a page is scored for. A check serves one or more of them.
/// </summary>
[Flags]
public enum SeoLens
{
    /// <summary>
    /// No lens.
    /// </summary>
    None = 0,

    /// <summary>
    /// Search engine optimization: rank in classic search results.
    /// </summary>
    Seo = 1,

    /// <summary>
    /// Answer engine optimization: be the direct answer, such as a featured snippet or a voice answer.
    /// </summary>
    Aeo = 2,

    /// <summary>
    /// Generative engine optimization: be cited in generative answers, such as AI search.
    /// </summary>
    Geo = 4,

    /// <summary>
    /// AI Overviews optimization: appear in the AI summaries of search engines.
    /// </summary>
    Aio = 8,

    /// <summary>
    /// Large language model optimization: be understood and represented correctly by AI models.
    /// </summary>
    Llmo = 16,

    /// <summary>
    /// Every lens.
    /// </summary>
    All = Seo | Aeo | Geo | Aio | Llmo,
}

/// <summary>
/// How much a check weighs in a score.
/// </summary>
public enum SeoCheckSeverity
{
    /// <summary>
    /// A hint; weight 0.5.
    /// </summary>
    Info,

    /// <summary>
    /// A small issue; weight 2.
    /// </summary>
    Minor,

    /// <summary>
    /// An issue that costs visibility; weight 5.
    /// </summary>
    Major,

    /// <summary>
    /// An issue that keeps the page out; weight 10, and a failure caps the scores of its lenses at 40.
    /// </summary>
    Critical,
}

/// <summary>
/// The outcome of a check.
/// </summary>
public enum SeoCheckStatus
{
    /// <summary>
    /// The check does not apply to the page, and does not count.
    /// </summary>
    NotApplicable,

    /// <summary>
    /// The page meets the check.
    /// </summary>
    Passed,

    /// <summary>
    /// The page meets the check in part.
    /// </summary>
    Warning,

    /// <summary>
    /// The page does not meet the check.
    /// </summary>
    Failed,
}

/// <summary>
/// The group a check is shown in.
/// </summary>
public enum SeoCheckCategory
{
    /// <summary>
    /// Crawling and indexing.
    /// </summary>
    Technical,

    /// <summary>
    /// The page's title, description, headings and text.
    /// </summary>
    Content,

    /// <summary>
    /// The page's schema.org structured data.
    /// </summary>
    StructuredData,

    /// <summary>
    /// Whether the page gives direct answers.
    /// </summary>
    Answers,

    /// <summary>
    /// Whether the page is easy to cite in generative answers.
    /// </summary>
    Generative,

    /// <summary>
    /// Whether AI agents may read the page and find it.
    /// </summary>
    AIAccess,
}
