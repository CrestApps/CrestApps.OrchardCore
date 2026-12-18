using System.Text.Json;
using CrestApps.OrchardCore.Seo.Audits;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Returns the latest audit of a content item's page: its scores and the checks it fails or meets in part, with the
/// fix each check recommends. It can run the audit again first.
/// </summary>
internal sealed class GetPageSeoReportTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getPageSeoReport";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The id of the content item."
        },
        "refresh": {
          "type": "boolean",
          "description": "Audit the published page again first, for example after a change was published. Takes a few seconds."
        }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns the SEO audit of a content item's published page: the 0-100 score and grade of each lens (seo, aeo, geo, aio, llmo), every check it fails or meets in part with the evidence and the recommended fix, and the ids of the checks it passes. Set refresh to audit the page again first.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["contentItemId", "refresh"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var contentItemId = ReadText(arguments, "contentItemId");

        if (string.IsNullOrEmpty(contentItemId))
        {
            return "Give the id of the content item in contentItemId. Find it with findSeoPages or searchForContentItems.";
        }

        var audits = services.GetRequiredService<SeoAuditService>();
        var audit = await audits.GetAsync(contentItemId);

        if (ReadBoolean(arguments, "refresh") == true || audit?.AuditedUtc is null)
        {
            var contentItem = await services.GetRequiredService<IContentManager>().GetAsync(contentItemId, VersionOptions.Published);

            if (contentItem is null)
            {
                return $"No published content item has the id '{contentItemId}'. Only published pages are audited.";
            }

            if (!await audits.IsAuditedTypeAsync(contentItem.ContentType))
            {
                return $"Pages of the content type '{contentItem.ContentType}' are not audited: the type has no pages of its own, or the SEO audit settings leave it out.";
            }

            audit = await audits.AuditAsync(contentItem, cancellationToken);
        }

        if (!string.IsNullOrEmpty(audit.Error))
        {
            return audit.Error switch
            {
                "NoBaseUrl" => "The page could not be audited: the site has no base URL. Set it in Settings > General.",
                "NoUrl" => "The page could not be audited: the content item has no URL.",
                "NotPublished" => "The page could not be audited: the content item is not published.",
                _ => $"The page could not be audited: {audit.Error}",
            };
        }

        return ToJson(new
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
            issues = audit.Checks
                .Where(check => check.Status is SeoCheckStatus.Failed or SeoCheckStatus.Warning)
                .OrderByDescending(check => check.Status)
                .ThenByDescending(check => check.Severity)
                .Select(check => new
                {
                    checkId = check.CheckId,
                    title = check.Title,
                    status = check.Status,
                    severity = check.Severity,
                    lenses = SeoLensNames.Ids(check.Lenses),
                    message = check.Message,
                    recommendation = check.Recommendation,
                    evidence = check.Evidence.Count == 0 ? null : check.Evidence,
                    source = check.Source,
                }),
            passedChecks = audit.Checks.Where(check => check.Status == SeoCheckStatus.Passed).Select(check => check.CheckId),
        });
    }
}
