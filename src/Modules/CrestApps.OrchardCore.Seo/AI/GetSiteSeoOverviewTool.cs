using System.Text.Json;
using CrestApps.OrchardCore.Seo.Audits;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Sums up the site's page audits: the average score of each lens, the pages in each grade and the issues found on the
/// most pages.
/// </summary>
internal sealed class GetSiteSeoOverviewTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getSiteSeoOverview";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sums up the site's SEO page audits: the average 0-100 score of each lens (seo, aeo, geo, aio, llmo), how many pages have each grade, and the checks failed on the most pages with their ids. Start here for site-wide questions, then use findSeoPages with an issue id or a grade.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => [];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var summary = await services.GetRequiredService<SeoAuditService>().GetSiteSummaryAsync(cancellationToken);

        if (summary.AuditedPages == 0)
        {
            return summary.WaitingPages > 0
                ? $"No page has been audited yet; {summary.WaitingPages} pages are waiting for their audit, which runs in the background every few minutes."
                : "No page has been audited yet. Pages are audited after they are published, or from Content > SEO > Overview with 'Audit all pages'.";
        }

        return ToJson(new
        {
            auditedPages = summary.AuditedPages,
            waitingPages = summary.WaitingPages,
            lastAuditedUtc = summary.LastAuditedUtc,
            averageScores = summary.Averages.ToDictionary(pair => SeoLensNames.Id(pair.Key), pair => pair.Value),
            pagesByGrade = summary.Grades.ToDictionary(grade => grade.Grade, grade => grade.Pages),
            topIssues = summary.Issues.Take(20).Select(issue => new
            {
                checkId = issue.CheckId,
                title = issue.Title,
                severity = issue.Severity,
                lenses = SeoLensNames.Ids(issue.Lenses),
                pages = issue.Pages,
            }),
            lenses = SeoLensNames.Definitions,
            note = "Scores come from published guidelines (Lighthouse, Google Search Central, research on generative engines). They are a guide to what to improve, not any search engine's ranking.",
        });
    }
}
