using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Agent.Editors;
using CrestApps.OrchardCore.AI.Agent.ProfileTemplates;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.AI.Agent.Profiles;

/// <summary>
/// Changes fields of an AI profile's or stored profile template's editor by replaying the editor through its display
/// drivers, the way <c>updateSiteSettings</c> replays a settings page: every section is posted with its current values
/// and the changes merged over them, so the drivers validate and save as the page does. The post runs on a copy; the
/// copy is saved only when the drivers accept it and, for a profile, when the tools, agents and connections it ends
/// up with pass the same rules as <c>setAIProfileCapabilities</c>. The running assistant is never changed.
/// </summary>
public sealed class UpdateAIProfileSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateAIProfileSettings";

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
        "changes": {
          "type": "object",
          "description": "The fields to change, keyed by section name and then by field name, as getAIProfileSettings returns them. Send only the fields to change; the others keep their values."
        }
      },
      "required": ["changes"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes fields of an AI profile's or stored profile template's editor, keyed by section and field as getAIProfileSettings returns them, by replaying the editor as its admin page does. Returns the fields that changed or the editor's errors. Never changes the running assistant.";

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
            return "Nothing was saved: give either profileId or templateId.";
        }

        var isTemplate = !string.IsNullOrWhiteSpace(templateId);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, isTemplate ? AIPermissions.ManageAIProfileTemplates : AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!AgentToolArguments.TryReadJsonObject(arguments, "changes", out var changes) || changes is null || changes.Count == 0)
        {
            return "Nothing was saved: changes must be an object keyed by section name and then by field name, as getAIProfileSettings returns them.";
        }

        return isTemplate
            ? await UpdateTemplateAsync(services, templateId.Trim(), changes, cancellationToken)
            : await UpdateProfileAsync(services, profileId.Trim(), changes, cancellationToken);
    }

    private static async Task<string> UpdateProfileAsync(IServiceProvider services, string profileId, JsonObject changes, CancellationToken cancellationToken)
    {
        var profileManager = services.GetRequiredService<IAIProfileManager>();
        var profile = await profileManager.FindByIdAsync(profileId, cancellationToken);

        if (profile is null)
        {
            return $"Nothing was saved: no AI profile has the ID '{profileId}'. Use listAIProfiles to find the ID.";
        }

        var title = AIConfigurationGuard.GetTitle(profile);
        var editPath = AIProfileToolSupport.GetProfileEditPath(services, profile.ItemId);

        if ((await AIConfigurationGuard.GetProtectedAsync(services, cancellationToken)).IsProtected(profile))
        {
            return AIProfileToolSupport.RunningAssistantRefusal($"the profile '{title}'", editPath);
        }

        var before = await AIProfileSettingsEditor.BuildAsync(services, profile);
        var problem = Check(before, changes, out var normalized);

        if (problem is not null)
        {
            return problem;
        }

        // The post runs on a copy, so a refused change leaves the stored profile as it was.
        var copy = profile.Clone();
        var formValues = EditorReplay.BuildFormValues(before, normalized);
        var updater = await AIProfileSettingsEditor.ReplayAsync(services, copy, formValues);

        if (!updater.ModelState.IsValid)
        {
            return Invalid(profile.ItemId, updater);
        }

        // The editor also holds the tools, agents and connections: the result must pass the capability rules.
        var refusal = await AIConfigurationGuard.CheckCapabilityChangeAsync(services, profile, copy, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        // The checked post is replayed on the stored profile: saving the copy itself would store a second one.
        updater = await AIProfileSettingsEditor.ReplayAsync(services, profile, formValues);

        if (!updater.ModelState.IsValid)
        {
            return Invalid(profile.ItemId, updater);
        }

        AIProfileToolSupport.SetVersionNote(services, profile, "Settings changed");
        await profileManager.UpdateAsync(profile, cancellationToken: cancellationToken);

        var after = await AIProfileSettingsEditor.BuildAsync(services, profile);

        return AgentToolResults.Json(new
        {
            saved = true,
            id = profile.ItemId,
            name = profile.Name,
            title,
            changed = after is null ? null : EditorReplay.GetChangedFields(before, after),
            editPath,
            versionsPath = AIProfileToolSupport.GetProfileVersionsPath(services, profile.ItemId),
            note = "The change is saved as a new version of the profile, so it can be restored.",
        });
    }

    private static async Task<string> UpdateTemplateAsync(IServiceProvider services, string templateId, JsonObject changes, CancellationToken cancellationToken)
    {
        var templateManager = services.GetRequiredService<IAIProfileTemplateManager>();
        var template = await ProfileTemplateToolSupport.FindStoredAsync(services, templateId, cancellationToken);

        if (template is null)
        {
            return await templateManager.FindByIdAsync(templateId, cancellationToken) is null
                ? $"Nothing was saved: no AI profile template has the ID '{templateId}'. Use listAIProfileTemplates to find it."
                : "Nothing was saved: the template is shipped with a module and cannot be changed. Create a stored template instead.";
        }

        var editPath = AIProfileToolSupport.GetTemplateEditPath(services, template.ItemId);

        if ((await AIConfigurationGuard.GetProtectedAsync(services, cancellationToken)).IsProtectedTemplate(template))
        {
            return AIProfileToolSupport.RunningAssistantRefusal($"the template '{ProfileTemplateToolSupport.GetTitle(template)}'", editPath);
        }

        var before = await AIProfileSettingsEditor.BuildAsync(services, template);
        var problem = Check(before, changes, out var normalized);

        if (problem is not null)
        {
            return problem;
        }

        var copy = template.Clone();
        var formValues = EditorReplay.BuildFormValues(before, normalized);
        var updater = await AIProfileSettingsEditor.ReplayAsync(services, copy, formValues);

        if (!updater.ModelState.IsValid)
        {
            return Invalid(template.ItemId, updater);
        }

        var validation = await templateManager.ValidateAsync(copy, cancellationToken);

        if (!validation.Succeeded)
        {
            return $"Nothing was saved: {string.Join(" ", validation.Errors.Select(error => error.ErrorMessage))}";
        }

        // The checked post is replayed on the stored template: saving the copy itself would store a second one.
        updater = await AIProfileSettingsEditor.ReplayAsync(services, template, formValues);

        if (!updater.ModelState.IsValid)
        {
            return Invalid(template.ItemId, updater);
        }

        await templateManager.UpdateAsync(template, cancellationToken: cancellationToken);

        var after = await AIProfileSettingsEditor.BuildAsync(services, template);

        return AgentToolResults.Json(new
        {
            saved = true,
            id = template.ItemId,
            name = template.Name,
            title = ProfileTemplateToolSupport.GetTitle(template),
            changed = after is null ? null : EditorReplay.GetChangedFields(before, after),
            editPath,
            note = "Profiles made from the template later get the change; profiles made from it before keep their settings.",
        });
    }

    private static string Invalid(string id, IUpdateModel updater)
        => AgentToolResults.Json(new
        {
            saved = false,
            id,
            errors = AIProfileSettingsEditor.DescribeErrors(updater),
            note = "Nothing was saved. Fix the fields named in the errors and try again.",
        });

    private static string Check(EditorModel before, JsonObject changes, out Dictionary<string, JsonObject> normalized)
    {
        normalized = null;

        if (before is null || before.Sections.Count == 0)
        {
            return "Nothing was saved: the editor has no section you can see.";
        }

        // Every section is posted again, and a driver binds its whole view model: a section the replay can't read
        // would be saved empty, so the whole editor is refused.
        if (before.Unsupported.Count > 0)
        {
            return $"Nothing was saved: this editor cannot be changed from the chat because {string.Join("; ", before.Unsupported)}. A person can change it on the admin page.";
        }

        var problems = EditorReplay.ValidateChanges(before, changes, out normalized, AIProfileSettingsEditor.ReadTool);

        return problems.Count > 0
            ? $"Nothing was saved: {string.Join(" ", problems)}"
            : null;
    }
}
