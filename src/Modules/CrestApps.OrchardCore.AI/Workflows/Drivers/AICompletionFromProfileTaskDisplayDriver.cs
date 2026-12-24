using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Workflows.Models;
using CrestApps.OrchardCore.AI.Workflows.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Liquid;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.AI.Workflows.Drivers;

/// <summary>
/// Display driver for the <see cref="AICompletionFromProfileTask"/> workflow activity.
/// </summary>
public sealed class AICompletionFromProfileTaskDisplayDriver : ActivityDisplayDriver<AICompletionFromProfileTask, AICompletionFromProfileTaskViewModel>
{
    private static readonly LocalizationSource _profileSource = LocalizationSource.Create<AICompletionFromProfileTaskDisplayDriver>("Profile");
    private static readonly LocalizationSource _promptSource = LocalizationSource.Create<AICompletionFromProfileTaskDisplayDriver>("Prompt");

    private readonly IAIProfileStore _profileStore;
    private readonly ILiquidTemplateManager _liquidTemplateManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionFromProfileTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="profileStore">The AI profile store used to retrieve profiles.</param>
    /// <param name="liquidTemplateManager">The Liquid template manager for template validation.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AICompletionFromProfileTaskDisplayDriver(
        IAIProfileStore profileStore,
        ILiquidTemplateManager liquidTemplateManager,
        IStringLocalizer<AICompletionFromProfileTaskDisplayDriver> stringLocalizer)
    {
        _profileStore = profileStore;
        _liquidTemplateManager = liquidTemplateManager;
        S = stringLocalizer;
    }

    protected override async ValueTask EditActivityAsync(AICompletionFromProfileTask activity, AICompletionFromProfileTaskViewModel model)
    {
        model.ProfileId = activity.ProfileId;
        model.PromptTemplate = activity.PromptTemplate;
        model.ResultPropertyName = activity.ResultPropertyName;

        model.Profiles = (await _profileStore.GetAllAsync())
            .Select(profile => new SelectListItem(profile.DisplayText, profile.ItemId));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AICompletionFromProfileTask activity, BuildEditorContext context)
    {
        return Combine(
            Initialize<AICompletionFromProfileTaskViewModel>(ActivityName + "_Fields_Edit", model => EditActivityAsync(activity, model))
                .Location(l => l.Zone("Content", "1").Card(_profileSource, "10")),
            Initialize<AICompletionFromProfileTaskViewModel>("AICompletionFromProfileTaskPrompt_Fields_Edit", model => EditActivityAsync(activity, model))
                .Location(l => l.Zone("Content", "1").Card(_promptSource, "20")));
    }

    public override async Task<IDisplayResult> UpdateAsync(AICompletionFromProfileTask activity, UpdateEditorContext context)
    {
        var model = new AICompletionFromProfileTaskViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrEmpty(model.ProfileId))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ProfileId), S["The profile is required."]);
        }
        else
        {
            var profile = await _profileStore.FindByIdAsync(model.ProfileId);

            if (profile is null)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ProfileId), S["The profile is invalid."]);
            }
        }

        if (string.IsNullOrEmpty(model.PromptTemplate))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.PromptTemplate), S["The prompt template is required."]);
        }
        else if (!_liquidTemplateManager.Validate(model.PromptTemplate, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.PromptTemplate), S["The prompt template is invalid."]);
        }

        if (string.IsNullOrWhiteSpace(model.ResultPropertyName))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ResultPropertyName), S["The property name is required."]);
        }

        activity.ProfileId = model.ProfileId;
        activity.PromptTemplate = model.PromptTemplate;
        activity.ResultPropertyName = model.ResultPropertyName?.Trim();

        return Edit(activity, context);
    }
}
