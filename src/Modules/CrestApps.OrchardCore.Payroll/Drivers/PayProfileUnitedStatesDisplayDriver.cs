using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// What the United States forms need to know of a person that no pay statement holds, with United States Payroll Filings
/// on: the occupations of their tips (a W-2's box 14b, a 1099-NEC's box 1c), whether the federal overtime
/// rule leaves them out and whether they do farm work.
/// </summary>
internal sealed class PayProfileUnitedStatesDisplayDriver : DisplayDriver<EmployeePayProfile>
{
    private static readonly LocalizationSource _unitedStatesSource = LocalizationSource.Create<PayProfileUnitedStatesDisplayDriver>("United States tax forms");

    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    public PayProfileUnitedStatesDisplayDriver(IStringLocalizerFactory localizerFactory, IStringLocalizer<PayProfileUnitedStatesDisplayDriver> stringLocalizer)
    {
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(EmployeePayProfile profile, BuildEditorContext context)
        => context.GroupId == PayrollConstants.MyPayEditorGroup
            ? null
            : Initialize<PayProfileUnitedStatesViewModel>("PayProfileUnitedStates_Edit", model =>
            {
                var codes = profile.TippedOccupationCodes ?? [];

                model.TippedOccupation = codes.ElementAtOrDefault(0);
                model.SecondTippedOccupation = codes.ElementAtOrDefault(1);
                model.ExemptFromFederalOvertime = profile.ExemptFromFederalOvertime;
                model.FarmWorker = profile.FarmWorker;

                // A code the list no longer has is still offered, so saving the page doesn't lose it.
                model.Occupations =
                [
                    .. UnitedStatesTippedOccupations.All.Select(occupation => new SelectListItem($"{occupation.Code} - {_localizerFactory.Localize(occupation.Title).Value}", occupation.Code)),
                    .. codes.Where(code => !UnitedStatesTippedOccupations.All.Any(occupation => occupation.Code == code)).Select(code => new SelectListItem(code, code)),
                ];
            }).Location(l => l.Zone("Content", "4").Card(_unitedStatesSource, "45"));

    public override async Task<IDisplayResult> UpdateAsync(EmployeePayProfile profile, UpdateEditorContext context)
    {
        if (context.GroupId == PayrollConstants.MyPayEditorGroup)
        {
            return null;
        }

        var model = new PayProfileUnitedStatesViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // How many and which shape is the profile handler's rule, as for a recipe.
        profile.TippedOccupationCodes = [.. new[] { model.TippedOccupation, model.SecondTippedOccupation }.Where(code => !string.IsNullOrEmpty(code)).Distinct(StringComparer.Ordinal)];
        profile.ExemptFromFederalOvertime = model.ExemptFromFederalOvertime;
        profile.FarmWorker = model.FarmWorker;

        return Edit(profile, context);
    }
}
