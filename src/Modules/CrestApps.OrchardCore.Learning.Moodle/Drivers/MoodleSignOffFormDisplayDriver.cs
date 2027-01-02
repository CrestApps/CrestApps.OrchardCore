using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Asks for the signature under a comparison.
/// </summary>
internal sealed class MoodleSignOffFormDisplayDriver : DisplayDriver<MoodleSignOffForm>
{
    private static readonly LocalizationSource _signatureSource = LocalizationSource.Create<MoodleSignOffFormDisplayDriver>("Signature");

    private const int MaximumNameLength = 200;
    private const int MaximumNoteLength = 2000;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSignOffFormDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleSignOffFormDisplayDriver(IStringLocalizer<MoodleSignOffFormDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(MoodleSignOffForm form, BuildEditorContext context)
        => Initialize<MoodleSignatureViewModel>("MoodleSignature_Edit", model =>
        {
            model.Name = form.Name;
            model.Note = form.Note;
        }).Location(l => l.Zone("Content", "1").Card(_signatureSource, "10"));

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(MoodleSignOffForm form, UpdateEditorContext context)
    {
        var model = new MoodleSignatureViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        form.Name = model.Name?.Trim();
        form.Note = model.Note?.Trim();

        if (string.IsNullOrEmpty(form.Name))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Name), S["Write your full name."]);
        }
        else if (form.Name.Length > MaximumNameLength)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Name), S["The name can have up to {0} characters.", MaximumNameLength]);
        }

        if (form.Note?.Length > MaximumNoteLength)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Note), S["The note can have up to {0} characters.", MaximumNoteLength]);
        }

        return Edit(form, context);
    }
}
