using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Certifications.Drivers;

/// <summary>
/// The editor of an education credit type: one card for the type and one for external learning. It edits the record
/// itself, so the Credit types page and the generic record tools (<c>saveRecord</c>) bind the same fields; the credit
/// service checks and saves the result.
/// </summary>
internal sealed class EducationCreditTypeEditDisplayDriver : DisplayDriver<EducationCreditType>
{
    internal readonly IStringLocalizer S;

    public EducationCreditTypeEditDisplayDriver(IStringLocalizer<EducationCreditTypeEditDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(EducationCreditType type, BuildEditorContext context)
    {
        return Combine(
            Initialize<EducationCreditTypeEditViewModel>("EducationCreditTypeGeneral_Edit", model => Populate(type, model))
                .Location(l => l.Zone("Content", "1").Card(S["Credit Type"], "10")),
            Initialize<EducationCreditTypeEditViewModel>("EducationCreditTypeExternalLearning_Edit", model => Populate(type, model))
                .Location(l => l.Zone("Content", "2").Card(S["External Learning"], "20")));
    }

    public override async Task<IDisplayResult> UpdateAsync(EducationCreditType type, UpdateEditorContext context)
    {
        var model = new EducationCreditTypeEditViewModel();

        await context.Updater.TryUpdateModelAsync(
            model,
            Prefix,
            m => m.Name,
            m => m.Unit,
            m => m.Description,
            m => m.AllowExternalLearning);

        type.Name = model.Name;
        type.Unit = model.Unit;
        type.Description = model.Description?.Trim();
        type.AllowExternalLearning = model.AllowExternalLearning;

        return Edit(type, context);
    }

    // The fields keep the names the page posts.
    protected override void BuildPrefix(EducationCreditType model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Populate(EducationCreditType type, EducationCreditTypeEditViewModel model)
    {
        model.Id = type.ItemId;
        model.Name = type.Name;
        model.Unit = type.Unit;
        model.Description = type.Description;
        model.AllowExternalLearning = type.AllowExternalLearning;
    }
}
