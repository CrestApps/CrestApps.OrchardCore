using System.Text.Json;
using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Indexes;
using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Finds audited pages by grade, lens score, failed check, content type or title, lowest score first.
/// </summary>
internal sealed class FindSeoPagesTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "findSeoPages";

    private const int MaximumPages = 50;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "lens": {
          "type": "string",
          "enum": ["seo", "aeo", "geo", "aio", "llmo"],
          "description": "The lens to sort by, lowest score first. Defaults to seo."
        },
        "maxScore": {
          "type": "integer",
          "description": "Only pages whose score for the lens is at most this."
        },
        "grade": {
          "type": "string",
          "enum": ["A", "B", "C", "D", "F"],
          "description": "Only pages with this SEO grade."
        },
        "issue": {
          "type": "string",
          "description": "Only pages that fail or meet in part this check id (from getSiteSeoOverview or getPageSeoReport)."
        },
        "contentType": {
          "type": "string",
          "description": "Only pages of this content type."
        },
        "query": {
          "type": "string",
          "description": "Only pages whose title contains this text."
        },
        "limit": {
          "type": "integer",
          "description": "The most pages to return, 1 to 50. Defaults to 10."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Finds audited pages, lowest score first, so the pages with the most to gain come first. Filter by lens score, SEO grade, a failed check id, content type or title text. Returns each page's id, title, URL, scores and its numbers of failed and partly met checks.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["lens", "maxScore", "grade", "issue", "contentType", "query", "limit"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var lensId = ReadText(arguments, "lens");
        var lens = SeoLens.Seo;

        if (!string.IsNullOrEmpty(lensId) && !SeoLensNames.TryParse(lensId, out lens))
        {
            return $"'{lensId}' is not a lens. Use seo, aeo, geo, aio or llmo.";
        }

        var grade = ReadText(arguments, "grade")?.ToUpperInvariant();

        if (!string.IsNullOrEmpty(grade) && !SeoAuditService.Grades.Contains(grade))
        {
            return $"'{grade}' is not a grade. Use A, B, C, D or F.";
        }

        var maxScore = ReadInteger(arguments, "maxScore");
        var issue = ReadText(arguments, "issue");
        var contentType = ReadText(arguments, "contentType");
        var text = ReadText(arguments, "query");
        var limit = Math.Clamp(ReadInteger(arguments, "limit") ?? 10, 1, MaximumPages);

        var session = services.GetRequiredService<ISession>();
        var query = session.QueryIndex<SeoPageAuditIndex>(index => index.AuditedUtc != null && index.SeoScore != null);

        if (!string.IsNullOrEmpty(contentType))
        {
            query = query.Where(index => index.ContentType == contentType);
        }

        if (!string.IsNullOrEmpty(text))
        {
            query = query.Where(index => index.DisplayText.Contains(text));
        }

        if (!string.IsNullOrEmpty(issue))
        {
            var ids = (await session.QueryIndex<SeoPageAuditIssueIndex>(index => index.CheckId == issue).ListAsync(cancellationToken))
                .Select(index => index.ContentItemId)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            if (ids.Length == 0)
            {
                return $"No audited page fails or meets in part the check '{issue}'.";
            }

            query = query.Where(index => index.ContentItemId.IsIn(ids));
        }

        var rows = (await query.ListAsync(cancellationToken))
            .Select(row => (Row: row, Score: SeoAuditService.GetScore(row, lens)))
            .Where(item => item.Score is not null)
            .Where(item => maxScore is null || item.Score <= maxScore)
            .Where(item => string.IsNullOrEmpty(grade) || SeoScoring.Grade(item.Row.SeoScore) == grade)
            .OrderBy(item => item.Score)
            .ThenBy(item => item.Row.DisplayText, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (rows.Count == 0)
        {
            return "No audited page matches.";
        }

        var shown = rows.Take(limit).ToList();
        var shownIds = shown.Select(item => item.Row.ContentItemId).ToArray();
        var urls = (await session.Query<SeoPageAudit, SeoPageAuditIndex>(index => index.ContentItemId.IsIn(shownIds)).ListAsync(cancellationToken))
            .ToDictionary(audit => audit.ContentItemId, audit => audit.Url, StringComparer.Ordinal);

        return ToJson(new
        {
            total = rows.Count,
            sortedBy = SeoLensNames.Id(lens),
            pages = shown.Select(item => new
            {
                contentItemId = item.Row.ContentItemId,
                displayText = item.Row.DisplayText,
                contentType = item.Row.ContentType,
                url = urls.GetValueOrDefault(item.Row.ContentItemId),
                scores = SeoScoring.Lenses.ToDictionary(SeoLensNames.Id, other => SeoAuditService.GetScore(item.Row, other)),
                grade = SeoScoring.Grade(item.Row.SeoScore),
                failed = item.Row.Failed,
                partlyMet = item.Row.Warnings,
                auditedUtc = item.Row.AuditedUtc is { } audited ? DateTime.SpecifyKind(audited, DateTimeKind.Utc) : (DateTime?)null,
            }),
        });
    }
}
