using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// What the federal forms need to know of an employer, with United States Payroll Filings on: the years it files Form
/// 944 in place of Form 941.
/// </summary>
internal sealed class EmployerUnitedStatesDisplayDriver : DisplayDriver<Employer>
{
    private static readonly LocalizationSource _unitedStatesSource = LocalizationSource.Create<EmployerUnitedStatesDisplayDriver>("United States");

    internal readonly IStringLocalizer S;

    public EmployerUnitedStatesDisplayDriver(IStringLocalizer<EmployerUnitedStatesDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Employer employer, BuildEditorContext context)
        => Initialize<EmployerUnitedStatesViewModel>("EmployerUnitedStates_Edit", model =>
        {
            model.Form944Years = string.Join(", ", employer.GetUnitedStatesSettings().Form944Years.Select(year => year.ToString(CultureInfo.InvariantCulture)));
        }).Location(l => l.Zone("Content", "6").Card(_unitedStatesSource, "58"));

    public override async Task<IDisplayResult> UpdateAsync(Employer employer, UpdateEditorContext context)
    {
        var model = new EmployerUnitedStatesViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var years = new List<int>();

        foreach (var text in (model.Form944Years ?? string.Empty).Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var year))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Form944Years), S["'{0}' isn't a year.", text]);

                continue;
            }

            years.Add(year);
        }

        // Which years are allowed is EmployerHandler's rule, as for a recipe.
        var settings = employer.GetUnitedStatesSettings();

        settings.Form944Years = [.. years.Distinct().Order()];
        employer.Put(settings);

        return Edit(employer, context);
    }
}
