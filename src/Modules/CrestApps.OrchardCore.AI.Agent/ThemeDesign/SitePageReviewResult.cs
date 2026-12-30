namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// What <see cref="SitePageReview"/> read on a page.
/// </summary>
/// <param name="Problems">What is wrong with the page, a sentence each.</param>
/// <param name="Links">The addresses on this site the page links to or shows.</param>
internal sealed record SitePageReviewResult(IReadOnlyList<string> Problems, IReadOnlyList<SitePageLink> Links);
