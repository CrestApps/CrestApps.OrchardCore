using System.Text.Json;
using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Audits a page now, as 'Audit now' does on its SEO report, and returns its scores and findings with the fix of each.
/// The page is named by its content item id or by its address, such as the page the user is on or a link they share.
/// </summary>
internal sealed class AuditSeoPageTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "auditSeoPage";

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
    public override string Description => "Runs an SEO scan of a published page now, named by contentItemId or by url (the page the user is on, or a link they share), saves it as the page's audit and returns the 0-100 score and grade of each lens (seo, aeo, geo, aio, llmo), every finding with its evidence, recommendation and fix (by whom and with which tools), and a fix plan. Takes a few seconds.";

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

        var contentManager = services.GetRequiredService<IContentManager>();
        var contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (contentItem is null)
        {
            return await contentManager.GetAsync(contentItemId, VersionOptions.Latest) is null
                ? $"No content item has the id '{contentItemId}'."
                : $"The content item '{contentItemId}' is not published. Only published pages are audited, because the audit reads the page visitors see.";
        }

        if (contentItem.TryGet<SearchOptimizationPart>(out var optimization) && optimization.ExcludeFromAudits)
        {
            return $"'{contentItem.DisplayText}' is excluded from audits by its Search Optimization part. Clear 'excludeFromAudits' with updateSearchOptimization and publish the draft to audit it.";
        }

        var audits = services.GetRequiredService<SeoAuditService>();

        if (!await audits.IsAuditedTypeAsync(contentItem.ContentType))
        {
            return $"Pages of the content type '{contentItem.ContentType}' are not audited: the type has no pages of its own, or the SEO audit settings leave it out (see configureSeoAudits).";
        }

        var audit = await audits.AuditAsync(contentItem, cancellationToken);

        return SeoAuditReport.GetError(audit) ?? ToJson(SeoAuditReport.Build(audit));
    }
}
