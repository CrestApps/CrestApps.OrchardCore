using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Models;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Writes a page audit as the SEO Expert's tools return it: the scores, the findings with the fix of each, and a plan
/// that sorts the findings by who can fix them.
/// </summary>
internal static class SeoAuditReport
{
    /// <summary>
    /// Says why an audit could not be made, or <see langword="null"/> when it was made.
    /// </summary>
    /// <param name="audit">The audit.</param>
    /// <returns>The message, or <see langword="null"/>.</returns>
    public static string GetError(SeoPageAudit audit)
        => string.IsNullOrEmpty(audit.Error)
            ? null
            : audit.Error switch
            {
                "NoBaseUrl" => "The page could not be audited: the site has no base URL. Set it in Settings > General.",
                "NoUrl" => "The page could not be audited: the content item has no URL.",
                "NotPublished" => "The page could not be audited: the content item is not published.",
                _ => $"The page could not be audited: {audit.Error}",
            };

    /// <summary>
    /// Builds the answer of a page audit.
    /// </summary>
    /// <param name="audit">The audit, made without an error.</param>
    /// <returns>The answer, to serialize.</returns>
    public static object Build(SeoPageAudit audit)
    {
        var issues = audit.Checks
            .Where(check => check.Status is SeoCheckStatus.Failed or SeoCheckStatus.Warning)
            .OrderByDescending(check => check.Status)
            .ThenByDescending(check => check.Severity)
            .Select(check => (Check: check, Fix: SeoFixGuide.Get(check.CheckId)))
            .ToList();

        return new
        {
            contentItemId = audit.ContentItemId,
            displayText = audit.DisplayText,
            contentType = audit.ContentType,
            url = audit.Url,
            auditedUtc = audit.AuditedUtc,
            statusCode = audit.StatusCode,
            title = audit.Title,
            metaDescription = audit.MetaDescription,
            words = audit.Words,
            readingEase = audit.ReadingEase,
            scores = SeoScoring.Lenses.ToDictionary(SeoLensNames.Id, lens => new
            {
                score = audit.GetScore(lens),
                grade = SeoScoring.Grade(audit.GetScore(lens)),
            }),
            issues = issues.Select(issue => new
            {
                checkId = issue.Check.CheckId,
                title = issue.Check.Title,
                status = issue.Check.Status,
                severity = issue.Check.Severity,
                lenses = SeoLensNames.Ids(issue.Check.Lenses),
                message = issue.Check.Message,
                recommendation = issue.Check.Recommendation,
                evidence = issue.Check.Evidence.Count == 0 ? null : issue.Check.Evidence,
                source = issue.Check.Source,
                fix = new
                {
                    by = issue.Fix.By,
                    tools = issue.Fix.Tools,
                    how = issue.Fix.How,
                },
            }),
            fixPlan = new
            {
                assistantCanFix = Ids(issues, SeoFixGuide.Assistant),
                needsFactsFromUser = Ids(issues, SeoFixGuide.AssistantWithFacts),
                settingsChanges = Ids(issues, SeoFixGuide.Settings),
                needsPerson = Ids(issues, SeoFixGuide.Person),
                note = "Content fixes are saved to drafts. The scores change after an editor publishes the draft and the page is audited again.",
            },
            passedChecks = audit.Checks.Where(check => check.Status == SeoCheckStatus.Passed).Select(check => check.CheckId),
        };
    }

    private static List<string> Ids(IEnumerable<(SeoPageAuditCheck Check, SeoFix Fix)> issues, string by)
        => issues.Where(issue => issue.Fix.By == by).Select(issue => issue.Check.CheckId).ToList();
}
