using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.PointOfSale.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.PointOfSale.Drivers;

/// <summary>
/// Builds and binds the editor of a department, whose fields are grouped in cards by their placement. The department's
/// rules (<see cref="PosDepartmentEditorRules"/>) are checked here, so the admin page and the AI record tools refuse the
/// same values. The fields carry the driver's own prefix (<c>PosDepartment.Name</c>), which the AI record tools need to
/// replay the editor; the page's color script finds the color field by its <c>data-department-color</c> attribute.
/// </summary>
internal sealed class PosDepartmentEditDisplayDriver : DisplayDriver<PosDepartment>
{
    private readonly PosDepartmentEditorRules _rules;

    internal readonly IStringLocalizer S;

    public PosDepartmentEditDisplayDriver(
        PosDepartmentEditorRules rules,
        IStringLocalizer<PosDepartmentEditDisplayDriver> stringLocalizer)
    {
        _rules = rules;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(PosDepartment department, BuildEditorContext context)
    {
        return Combine(
            Initialize<PosDepartmentEditViewModel>("PosDepartmentGeneral_Edit", model => _rules.PopulateAsync(department, model))
                .Location(l => l.Zone("Content", "1").Card(S["Department"], "10")),
            Initialize<PosDepartmentEditViewModel>("PosDepartmentLimits_Edit", model => _rules.PopulateAsync(department, model))
                .Location(l => l.Zone("Content", "2").Card(S["Key and Limits"], "20")));
    }

    public override async Task<IDisplayResult> UpdateAsync(PosDepartment department, UpdateEditorContext context)
    {
        var model = new PosDepartmentEditViewModel();

        await context.Updater.TryUpdateModelAsync(
            model,
            Prefix,
            m => m.Name,
            m => m.Number,
            m => m.TaxCategoryCode,
            m => m.Position,
            m => m.IsEnabled,
            m => m.Color,
            m => m.MinimumAmount,
            m => m.MaximumAmount);

        foreach (var (field, message) in await _rules.ValidateAsync(model, department.ItemId))
        {
            // A problem of no one field shows in the page's summary.
            if (string.IsNullOrEmpty(field))
            {
                context.Updater.ModelState.AddModelError(string.Empty, message);
            }
            else
            {
                context.Updater.ModelState.AddModelError(Prefix, field, message);
            }
        }

        PosDepartmentEditorRules.Apply(model, department);

        return Edit(department, context);
    }
}
