using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Agent.Editors;
using CrestApps.OrchardCore.AI.Agent.ProfileTemplates;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.Profiles;

/// <summary>
/// Reads the editor of an AI profile or a stored profile template, section by section, as its admin page shows it:
/// every section an AI feature adds (analytics, data extraction, post-session tasks, guardrails, data privacy, prompt
/// security, session, chat mode and voice, speech, speaking style, response handler, admin menu, contact memory, data
/// source, memory, documents, WebMCP, orchestrators, flow...) with its values and a field schema. Secrets are never
/// shown. <c>updateAIProfileSettings</c> changes the same fields.
/// </summary>
public sealed class GetAIProfileSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getAIProfileSettings";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "profileId": {
          "type": "string",
          "description": "The ID of the profile, from listAIProfiles. Give this or templateId."
        },
        "templateId": {
          "type": "string",
          "description": "The ID of a stored profile template, from listAIProfileTemplates. Give this or profileId."
        },
        "sections": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The sections to read with their values and field schema. Leave it out to list every section with its field names only, then ask again for the sections you need."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads the sections of an AI profile's or profile template's editor, as its admin page shows them. Without sections it lists every section and its fields; with sections it returns their values and field schema. Secrets are never shown.";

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

        arguments.TryGetFirstString("profileId", out var profileId);
        arguments.TryGetFirstString("templateId", out var templateId);

        if (string.IsNullOrWhiteSpace(profileId) == string.IsNullOrWhiteSpace(templateId))
        {
            return "Nothing was read: give either profileId or templateId.";
        }

        if (!AgentToolArguments.TryReadStrings(arguments, "sections", out var sections))
        {
            return "Nothing was read: sections must be a list of section names.";
        }

        var isTemplate = !string.IsNullOrWhiteSpace(templateId);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, isTemplate ? AIPermissions.ManageAIProfileTemplates : AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        EditorModel editor;
        string id, name, title, editPath;

        if (isTemplate)
        {
            var template = await ProfileTemplateToolSupport.FindStoredAsync(services, templateId, cancellationToken);

            if (template is null)
            {
                return $"Nothing was read: no stored AI profile template has the ID '{templateId}'. Use listAIProfileTemplates to find it; a template shipped with a module has no editor.";
            }

            editor = await AIProfileSettingsEditor.BuildAsync(services, template);
            (id, name, title, editPath) = (template.ItemId, template.Name, ProfileTemplateToolSupport.GetTitle(template), AIProfileToolSupport.GetTemplateEditPath(services, template.ItemId));
        }
        else
        {
            var profile = await services.GetRequiredService<IAIProfileManager>().FindByIdAsync(profileId.Trim(), cancellationToken);

            if (profile is null)
            {
                return $"Nothing was read: no AI profile has the ID '{profileId}'. Use listAIProfiles to find the ID.";
            }

            editor = await AIProfileSettingsEditor.BuildAsync(services, profile);
            (id, name, title, editPath) = (profile.ItemId, profile.Name, AIConfigurationGuard.GetTitle(profile), AIProfileToolSupport.GetProfileEditPath(services, profile.ItemId));
        }

        if (editor is null || editor.Sections.Count == 0)
        {
            return "Nothing was read: the editor has no section you can see.";
        }

        var unknown = (sections ?? [])
            .Where(requested => !editor.Sections.Any(section => string.Equals(section.Name, requested, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (unknown.Count > 0)
        {
            return $"Nothing was read: there is no section {string.Join(", ", unknown.Select(section => $"'{section}'"))}. The sections are: {string.Join(", ", editor.Sections.Select(section => section.Name))}.";
        }

        var detailed = sections is { Count: > 0 };

        return AgentToolResults.Json(new
        {
            kind = isTemplate ? "template" : "profile",
            id,
            name,
            title,
            sections = editor.Sections
                .Where(section => !detailed || sections.Contains(section.Name, StringComparer.OrdinalIgnoreCase))
                .Select(section => detailed
                    ? (object)new
                    {
                        name = section.Name,
                        values = EditorReplay.DescribeValues(section),
                        schema = EditorReplay.BuildSchema(section),
                    }
                    : new
                    {
                        name = section.Name,
                        fields = section.Fields.Where(field => field.Kind != EditorFieldKind.Fixed).Select(field => field.Name).ToArray(),
                    })
                .ToList(),
            cannotChange = editor.Unsupported.Count > 0 ? editor.Unsupported : null,
            editPath,
            note = detailed
                ? "Change fields with updateAIProfileSettings, keyed by section and then by field. Tools, agents, MCP and A2A connections are set with setAIProfileCapabilities."
                : "Ask again with sections to read their values and field schema.",
        });
    }
}
