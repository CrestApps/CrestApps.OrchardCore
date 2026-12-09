using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Assessments.Services;
using CrestApps.OrchardCore.Learning.Assessments.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Assessments.Drivers;

/// <summary>
/// The editor of a grade scale record that the generic AI record tools replay (the <c>gradeScale</c> kind): its name and
/// its bands, rows of a lowest percentage, a label and whether the band passes. It binds the rows as the Grade scales page
/// does (<see cref="GradeScaleEditor.ToBands"/>); <see cref="GradeScaleEditor.ValidateAsync"/> checks them before a save.
/// The Grade scales page edits the same fields through <see cref="GradeScaleEditViewModel"/>.
/// </summary>
internal sealed class GradeScaleRecordEditorDisplayDriver : DisplayDriver<GradeScale>
{
    /// <inheritdoc />
    public override IDisplayResult Edit(GradeScale scale, BuildEditorContext context)
        => Initialize<GradeScaleRecordEditViewModel>("GradeScaleRecord_Edit", model =>
        {
            model.Name = scale.Name;
            model.Bands = (scale.Bands ?? [])
                .OrderByDescending(band => band.MinPercent)
                .Select(band => new GradeBandRowViewModel { MinPercent = band.MinPercent, Label = band.Label, Passing = band.Passing })
                .ToList();
        }).Location("Content:1");

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(GradeScale scale, UpdateEditorContext context)
    {
        var model = new GradeScaleRecordEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        scale.Name = model.Name?.Trim();
        scale.Bands = GradeScaleEditor.ToBands(model.Bands);

        return Edit(scale, context);
    }
}
