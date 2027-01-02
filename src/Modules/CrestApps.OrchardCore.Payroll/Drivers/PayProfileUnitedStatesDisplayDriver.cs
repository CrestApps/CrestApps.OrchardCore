using CrestApps.Core.Models;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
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
/// rule leaves them out, whether they do farm work, and what a few states' wage reports ask of each employee.
/// </summary>
internal sealed class PayProfileUnitedStatesDisplayDriver : DisplayDriver<EmployeePayProfile>
{
    private static readonly LocalizationSource _unitedStatesSource = LocalizationSource.Create<PayProfileUnitedStatesDisplayDriver>("United States tax forms");

    // The list is the Treasury's: 72 codes, of three digits.
    private const int MaximumOccupations = 1000;

    private readonly ITippedOccupationManager _occupations;

    internal readonly IStringLocalizer S;

    public PayProfileUnitedStatesDisplayDriver(ITippedOccupationManager occupations, IStringLocalizer<PayProfileUnitedStatesDisplayDriver> stringLocalizer)
    {
        _occupations = occupations;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(EmployeePayProfile profile, BuildEditorContext context)
        => context.GroupId == PayrollConstants.MyPayEditorGroup
            ? null
            : Initialize<PayProfileUnitedStatesViewModel>("PayProfileUnitedStates_Edit", async model =>
            {
                var codes = profile.TippedOccupationCodes ?? [];
                var occupations = (await _occupations.PageAsync(1, MaximumOccupations, new QueryContext())).Entries.OrderBy(occupation => occupation.Code, StringComparer.Ordinal).ToList();

                model.TippedOccupation = codes.ElementAtOrDefault(0);
                model.SecondTippedOccupation = codes.ElementAtOrDefault(1);
                model.ExemptFromFederalOvertime = profile.ExemptFromFederalOvertime;
                model.FarmWorker = profile.FarmWorker;
                model.OccupationCode = profile.OccupationCode;
                model.WorkAreaCode = profile.WorkAreaCode;
                model.Gender = profile.Gender;
                model.Genders =
                [
                    new SelectListItem(S["Not recorded"], nameof(PayProfileGender.Unspecified)),
                    new SelectListItem(S["Female"], nameof(PayProfileGender.Female)),
                    new SelectListItem(S["Male"], nameof(PayProfileGender.Male)),
                ];

                // A code the list no longer has is still offered, so saving the page doesn't lose it.
                model.Occupations =
                [
                    .. occupations.Select(occupation => new SelectListItem($"{occupation.Code} - {occupation.Title}", occupation.Code)),
                    .. codes.Where(code => !occupations.Exists(occupation => occupation.Code == code)).Select(code => new SelectListItem(code, code)),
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
        profile.OccupationCode = model.OccupationCode;
        profile.WorkAreaCode = model.WorkAreaCode;
        profile.Gender = model.Gender;

        return Edit(profile, context);
    }
}
