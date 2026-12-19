using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Tools.Drivers;

/// <summary>
/// Edits who may call a tool instance, what it does, whether each call needs an approval, and whether the MCP server
/// and WebMCP may offer it (<see cref="AIToolInstanceAccessMetadata"/>), within what the instance's source requires.
/// </summary>
internal sealed class AIToolInstanceAccessDisplayDriver : DisplayDriver<AIToolInstance>
{
    private readonly AIToolAccessRuleEditor _ruleEditor;
    private readonly AIOptions _aiOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolInstanceAccessDisplayDriver"/> class.
    /// </summary>
    /// <param name="ruleEditor">The access rule editor.</param>
    /// <param name="aiOptions">The AI options, which hold what each source requires.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolInstanceAccessDisplayDriver(
        AIToolAccessRuleEditor ruleEditor,
        IOptions<AIOptions> aiOptions,
        IStringLocalizer<AIToolInstanceAccessDisplayDriver> stringLocalizer)
    {
        _ruleEditor = ruleEditor;
        _aiOptions = aiOptions.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AIToolInstance instance, BuildEditorContext context)
    {
        return Initialize<AIToolAccessRuleViewModel>("AIToolAccessRule_Edit", model => PopulateAsync(model, instance))
            .Location(l => l.Zone("Content", "1").Card(AIToolAccessRuleEditor.CardName, "60"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AIToolInstance instance, UpdateEditorContext context)
    {
        var model = new AIToolAccessRuleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        instance.TryGet<AIToolInstanceAccessMetadata>(out var previous);

        // Read after the source's own editor, so a change that raises the minimum (an HTTP request turned into a
        // DELETE) applies to this save.
        var sourceAccess = _aiOptions.GetToolInstanceSourceAccess(instance.Source);
        var minimumKind = sourceAccess.GetMinimumKind(instance);

        if (!Enum.IsDefined(model.Kind))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Kind), S["Choose what the tool does."]);
        }

        var kind = Enum.IsDefined(model.Kind) ? minimumKind.Max(model.Kind) : minimumKind;
        var storedKind = minimumKind.Max(previous?.Kind ?? AIToolKind.Unspecified);

        // Managing tool instances is not enough to open one to more callers, lower what it does or turn its approval off.
        var refused = await _ruleEditor.ValidateLooseningAsync(
            AIToolAccessResourceType.ToolInstance,
            new AIToolAccessLevel(previous?.Callers ?? AIToolCallers.Default, storedKind, (previous?.RequiresApproval ?? false) || storedKind.RequiresApproval()),
            new AIToolAccessLevel(model.Callers, kind, model.RequiresApproval || kind.RequiresApproval()),
            context.Updater.ModelState,
            Prefix);

        if (refused != AIToolAccessLoosening.None)
        {
            AIToolAccessRuleEditor.KeepStored(model, refused, previous, storedKind, previous?.RequiresApproval ?? false);
            kind = minimumKind.Max(model.Kind);
        }

        await _ruleEditor.ValidateAsync(model, previous, sourceAccess.IsAnyoneAllowed(kind), context.Updater.ModelState, Prefix);

        var access = previous ?? new AIToolInstanceAccessMetadata();

        AIToolAccessRuleEditor.Apply(model, access);
        access.Kind = kind;
        access.RequiresApproval = model.RequiresApproval;
        access.ExposeToMcp = model.ExposeToMcp;
        access.ExposeToWebMcp = model.ExposeToWebMcp;

        instance.Put(access);

        return Edit(instance, context);
    }

    private async ValueTask PopulateAsync(AIToolAccessRuleViewModel model, AIToolInstance instance)
    {
        instance.TryGet<AIToolInstanceAccessMetadata>(out var access);
        access ??= new AIToolInstanceAccessMetadata();

        var sourceAccess = _aiOptions.GetToolInstanceSourceAccess(instance.Source);
        var minimumKind = sourceAccess.GetMinimumKind(instance);

        await _ruleEditor.PopulateAsync(model, access, AIToolInstanceEffectiveAccess.GetResource(instance));

        model.ShowKind = true;
        model.ShowApproval = true;
        model.ShowExposure = true;
        model.MinimumKind = minimumKind;
        model.DefaultKind = minimumKind;
        model.Kind = minimumKind.Max(access.Kind);
        model.KindOptions = AIToolAccessRuleEditor.GetKindOptions(minimumKind);
        model.AllowsAnyone = sourceAccess.IsAnyoneAllowed(model.Kind);
        model.RequiresApproval = access.RequiresApproval;
        model.ExposeToMcp = access.ExposeToMcp;
        model.ExposeToWebMcp = access.ExposeToWebMcp;
        model.Hint = S["The rule decides who is offered this instance and who may call it, on every path: chats, agents, voice, the MCP server and WebMCP."];
    }
}
