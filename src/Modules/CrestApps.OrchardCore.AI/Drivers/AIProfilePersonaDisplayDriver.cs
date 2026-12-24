using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Drivers;

/// <summary>
/// Adds the persona picker to the AI profile editor.
/// </summary>
internal sealed class AIProfilePersonaDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _instructionsSource = LocalizationSource.Create<AIProfilePersonaDisplayDriver>("Instructions");

    private readonly IAIPersonaManager _personaManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfilePersonaDisplayDriver"/> class.
    /// </summary>
    /// <param name="personaManager">The persona manager, which lists the personas to pick from.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfilePersonaDisplayDriver(
        IAIPersonaManager personaManager,
        IStringLocalizer<AIProfilePersonaDisplayDriver> stringLocalizer)
    {
        _personaManager = personaManager;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        // Above the system instructions: the persona says who the assistant is before they say what it does.
        return Initialize<AIPersonaPickerViewModel>("AIPersonaPicker_Edit", model => _personaManager.PopulatePersonaPickerAsync(model, profile))
            .Location(l => l.Zone("Content", "3").Card(_instructionsSource, "4"));
    }

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        var model = new AIPersonaPickerViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        profile.SetPersona(model.PersonaId);

        return Edit(profile, context);
    }
}
