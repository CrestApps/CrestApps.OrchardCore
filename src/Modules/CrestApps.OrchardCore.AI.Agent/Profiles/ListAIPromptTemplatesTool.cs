using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.Profiles;

/// <summary>
/// Lists the prompt templates the profile editor's picker offers: the ones modules ship in their prompt folders and the
/// stored SystemPrompt templates, with their parameters. <c>saveAIProfile</c> selects them by ID.
/// </summary>
public sealed class ListAIPromptTemplatesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listAIPromptTemplates";

    private const int MaxResults = 100;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "category": {
          "type": "string",
          "description": "Only the templates of this category."
        },
        "query": {
          "type": "string",
          "description": "Only the templates whose ID, title or description contains this text."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the prompt templates the profile editor's picker offers, including the ones modules ship, with their category, description and parameters. saveAIProfile selects them by ID in promptTemplateIds.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        // As the picker on the profile editor: the people who manage profiles see it.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var selectionService = services.GetService<PromptTemplateSelectionService>();

        if (selectionService is null)
        {
            return "Nothing was listed: prompt templates are not available on this site.";
        }

        arguments.TryGetFirstString("category", out var category);
        arguments.TryGetFirstString("query", out var query);
        category = category?.Trim();
        query = query?.Trim();

        var templates = (await selectionService.ListAsync())
            .Where(template => template.Metadata.IsListable)
            .Where(template => string.IsNullOrEmpty(category) || string.Equals(template.Metadata.Category?.Trim(), category, StringComparison.OrdinalIgnoreCase))
            .Where(template => string.IsNullOrEmpty(query) ||
                template.Id?.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
                template.Metadata.Title?.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
                template.Metadata.Description?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
            .OrderBy(template => template.Metadata.Category ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(template => template.Metadata.Title ?? template.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return AgentToolResults.Json(new
        {
            total = templates.Count,
            truncated = templates.Count > MaxResults,
            templates = templates.Take(MaxResults).Select(template => new
            {
                id = template.Id,
                title = template.Metadata.Title ?? template.Id,
                description = template.Metadata.Description,
                category = template.Metadata.Category ?? "General",
                source = template.Source,
                feature = template.FeatureId,
                parameters = template.Metadata.Parameters?.Count > 0
                    ? template.Metadata.Parameters.Select(parameter => new { name = parameter.Name, description = parameter.Description }).ToArray()
                    : null,
            }).ToList(),
            note = "Select templates with saveAIProfile's promptTemplateIds; the picker on the profile's Instructions card shows the same list.",
        });
    }
}
