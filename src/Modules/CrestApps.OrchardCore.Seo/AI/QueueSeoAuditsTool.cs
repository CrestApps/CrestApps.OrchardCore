using System.Text.Json;
using CrestApps.OrchardCore.Seo.Audits;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Asks for every page, or the pages of one content type, to be audited again in the background, as 'Audit all pages'
/// does on the SEO overview.
/// </summary>
internal sealed class QueueSeoAuditsTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "queueSeoAudits";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentType": {
          "type": "string",
          "description": "The technical name of the content type whose pages to audit, such as BlogPost. Leave it out to audit every page."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Queues an SEO audit of every page, or of the pages of one content type. A background task audits them over the next minutes, a few pages a minute; pages never audited are audited too. Use auditSeoPage to audit one page now.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["contentType"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var contentType = ReadText(arguments, "contentType");
        var audits = services.GetRequiredService<SeoAuditService>();
        var auditedTypes = await audits.GetAuditedTypesAsync();

        if (!string.IsNullOrEmpty(contentType) && !auditedTypes.Contains(contentType))
        {
            return $"Pages of the content type '{contentType}' are not audited. The audited types are: {(auditedTypes.Count == 0 ? "none" : string.Join(", ", auditedTypes.Order(StringComparer.Ordinal)))}.";
        }

        var queued = await audits.QueueAsync(contentType, cancellationToken);

        return ToJson(new
        {
            queued,
            contentType,
            message = string.IsNullOrEmpty(contentType)
                ? $"{queued} pages will be audited again over the next minutes. Pages never audited are audited too. Use getSiteSeoOverview later to see the results."
                : $"{queued} pages of {contentType} will be audited over the next minutes. Use findSeoPages with this content type later to see the results.",
        });
    }
}
