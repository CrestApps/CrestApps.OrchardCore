using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

/// <summary>
/// Edits which clients of the MCP server may list and read a prompt (<see cref="McpCapabilityAccessMetadata"/>). A prompt
/// saved without a rule needs its own permission (<c>AccessMcpPrompt_{id}</c>). Reading a prompt only reads data, so
/// anyone may be allowed.
/// </summary>
internal sealed class McpPromptAccessDisplayDriver : DisplayDriver<McpPrompt>
{
    private readonly AIToolAccessRuleEditor _ruleEditor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpPromptAccessDisplayDriver"/> class.
    /// </summary>
    /// <param name="ruleEditor">The access rule editor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpPromptAccessDisplayDriver(
        AIToolAccessRuleEditor ruleEditor,
        IStringLocalizer<McpPromptAccessDisplayDriver> stringLocalizer)
    {
        _ruleEditor = ruleEditor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(McpPrompt entry, BuildEditorContext context)
    {
        return Initialize<AIToolAccessRuleViewModel>("AIToolAccessRule_Edit", async model =>
        {
            entry.TryGet<McpCapabilityAccessMetadata>(out var access);

            await _ruleEditor.PopulateAsync(model, access, GetResource(entry));

            model.Hint = S["The rule decides which clients of the MCP server see this prompt in their list and may read it. The MCP server's settings must expose it too."];
        }).Location(l => l.Zone("Content", "5").Card(AIToolAccessRuleEditor.CardName, "50"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(McpPrompt entry, UpdateEditorContext context)
    {
        var model = new AIToolAccessRuleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var access = entry.TryGet<McpCapabilityAccessMetadata>(out var stored)
            ? stored
            : new McpCapabilityAccessMetadata();

        var refused = await _ruleEditor.ValidateLooseningAsync(
            AIToolAccessResourceType.McpPrompt,
            new AIToolAccessLevel(access.Callers, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(access, GetResource(entry))),
            new AIToolAccessLevel(model.Callers, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(model, GetResource(entry))),
            context.Updater.ModelState,
            Prefix);

        AIToolAccessRuleEditor.KeepStored(model, refused, access, AIToolKind.Unspecified, false);

        await _ruleEditor.ValidateAsync(model, access, AIToolAccessRuleEditor.IsAnyoneAllowed(AIToolKind.Read), context.Updater.ModelState, Prefix);

        AIToolAccessRuleEditor.Apply(model, access);
        entry.Put(access);

        return Edit(entry, context);
    }

    private static AIToolAccessResource GetResource(McpPrompt entry)
        => new(AIToolAccessResourceType.McpPrompt, entry.ItemId, entry.Prompt?.Name ?? entry.Name ?? entry.ItemId);
}
