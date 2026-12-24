using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.AI.Drivers;

/// <summary>
/// Edits who may call an agent profile (<see cref="AIAgentAccessMetadata"/>). An agent saved without a rule needs its own
/// permission (<c>AccessAIAgent_{name}</c>). An agent is External: it runs its own tools, each offered and checked for
/// the same caller.
/// </summary>
internal sealed class AIProfileAgentAccessDisplayDriver : DisplayDriver<AIProfile>
{
    private readonly AIToolAccessRuleEditor _ruleEditor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileAgentAccessDisplayDriver"/> class.
    /// </summary>
    /// <param name="ruleEditor">The access rule editor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileAgentAccessDisplayDriver(
        AIToolAccessRuleEditor ruleEditor,
        IStringLocalizer<AIProfileAgentAccessDisplayDriver> stringLocalizer)
    {
        _ruleEditor = ruleEditor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        if (profile.Type != AIProfileType.Agent)
        {
            return null;
        }

        return Initialize<AIToolAccessRuleViewModel>("AIToolAccessRule_Edit", async model =>
        {
            profile.TryGet<AIAgentAccessMetadata>(out var access);

            await _ruleEditor.PopulateAsync(model, access, GetResource(profile));

            model.Hint = S["The rule decides who is offered this agent and who may call it, in chats, over the MCP server and the A2A host. Each tool the agent runs is also checked for the same caller."];
        }).Location(l => l.Zone("Content", "5").Card(AIToolAccessRuleEditor.CardName, "45"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        // The profile's type was just set by its main editor; only agents have a rule.
        if (profile.Type != AIProfileType.Agent)
        {
            return Edit(profile, context);
        }

        var model = new AIToolAccessRuleViewModel();

        // A profile turned into an agent in this post had no card, so it posts nothing and keeps the default: its own
        // permission.
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var access = profile.TryGet<AIAgentAccessMetadata>(out var stored)
            ? stored
            : new AIAgentAccessMetadata();

        var refused = await _ruleEditor.ValidateLooseningAsync(
            AIToolAccessResourceType.AgentProfile,
            new AIToolAccessLevel(access.Callers, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(access, GetResource(profile))),
            new AIToolAccessLevel(model.Callers, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(model, GetResource(profile))),
            context.Updater.ModelState,
            Prefix);

        AIToolAccessRuleEditor.KeepStored(model, refused, access, AIToolKind.Unspecified, false);

        await _ruleEditor.ValidateAsync(model, access, AIToolAccessRuleEditor.IsAnyoneAllowed(AIToolKind.External), context.Updater.ModelState, Prefix);

        AIToolAccessRuleEditor.Apply(model, access);
        profile.Put(access);

        return Edit(profile, context);
    }

    private static AIToolAccessResource GetResource(AIProfile profile)
        => new(AIToolAccessResourceType.AgentProfile, profile.ItemId, profile.Name);
}
