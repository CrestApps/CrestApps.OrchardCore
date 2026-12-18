using System.Text.Json;
using CrestApps.OrchardCore.Seo.Audits;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Returns the latest audit of a page: its scores and the checks it fails or meets in part, with the fix of each. The
/// page is named by its content item id or by its address. To audit the page again, the SEO Expert uses
/// <see cref="AuditSeoPageTool"/>, which needs the permission to run audits.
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
        "url": {
          "type": "string",
          "description": "Instead of contentItemId: the address of the page, such as https://example.com/about, /about, /about.md, or the admin address of the item's editor or SEO report. For the page the user is on, give that page's address."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns the latest SEO audit of a page, named by contentItemId or by url: the 0-100 score and grade of each lens (seo, aeo, geo, aio, llmo), every check it fails or meets in part with the evidence, the recommendation and how to fix it (by whom and with which tools), a fix plan, and the ids of the checks it passes. It does not audit the page again; use auditSeoPage for that.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["contentItemId", "url"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var (contentItemId, error) = await SeoPageResolver.ResolveAsync(services, ReadText(arguments, "contentItemId"), ReadText(arguments, "url"));

        if (error is not null)
        {
            return error;
        }

        var audit = await services.GetRequiredService<SeoAuditService>().GetAsync(contentItemId);

        if (audit?.AuditedUtc is null)
        {
            return $"The page with the content item id '{contentItemId}' has not been audited yet. Audit it now with auditSeoPage.";
        }

        return SeoAuditReport.GetError(audit) ?? ToJson(SeoAuditReport.Build(audit));
    }
}
