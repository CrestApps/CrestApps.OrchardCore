using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Asks why differences are accepted.
/// </summary>
internal sealed class MoodleAcceptanceFormDisplayDriver : DisplayDriver<MoodleAcceptanceForm>
{
    private static readonly LocalizationSource _reasonSource = LocalizationSource.Create<MoodleAcceptanceFormDisplayDriver>("Reason");

    private const int MaximumLength = 500;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleAcceptanceFormDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleAcceptanceFormDisplayDriver(IStringLocalizer<MoodleAcceptanceFormDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(MoodleAcceptanceForm form, BuildEditorContext context)
        => Initialize<MoodleExplanationViewModel>("MoodleExplanation_Edit", model => model.Explanation = form.Explanation)
            .Location(l => l.Zone("Content", "1").Card(_reasonSource, "10"));

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(MoodleAcceptanceForm form, UpdateEditorContext context)
    {
        var model = new MoodleExplanationViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        form.Explanation = model.Explanation?.Trim();

        if (string.IsNullOrEmpty(form.Explanation))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Explanation), S["Write why the differences are fine."]);
        }
        else if (form.Explanation.Length > MaximumLength)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Explanation), S["The reason can have up to {0} characters.", MaximumLength]);
        }

        return Edit(form, context);
    }
}
