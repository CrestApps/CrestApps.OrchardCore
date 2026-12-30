using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.Payroll.ViewComponents;

/// <summary>
/// The banner that says a changed tax rule applies to pay that went out, for people who may correct it.
/// </summary>
public sealed class OpenPayTaxReviewsViewComponent : ViewComponent
{
    private readonly IMissingTaxService _missing;
    private readonly PayrollEmployerPicker _picker;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenPayTaxReviewsViewComponent"/> class.
    /// </summary>
    /// <param name="missing">The reviews.</param>
    /// <param name="picker">The employers the user may work with.</param>
    public OpenPayTaxReviewsViewComponent(IMissingTaxService missing, PayrollEmployerPicker picker)
    {
        _missing = missing;
        _picker = picker;
    }

    /// <summary>
    /// Renders the banner.
    /// </summary>
    /// <returns>The view, or nothing.</returns>
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var (employers, _) = await _picker.PickAsync(UserClaimsPrincipal, PayrollPermissions.ManagePayrollFilings, null, HttpContext.RequestAborted);

        if (employers is null)
        {
            return Content(string.Empty);
        }

        var open = (await _missing.ListReviewsAsync([.. employers.Select(employer => employer.ItemId)], openOnly: true, HttpContext.RequestAborted))
            .Select(review => review.EmployerId)
            .ToHashSet(StringComparer.Ordinal);

        return open.Count == 0 ? Content(string.Empty) : View(employers.Where(employer => open.Contains(employer.ItemId)).ToList());
    }
}
