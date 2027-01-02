using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Controllers;

/// <summary>
/// Shows what a pay profile would be paid for the current period of its schedule, without keeping anything: the
/// lines, the taxes, net pay and its split, and the warnings of the calculation.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.Payroll)]
// Pay is private: the signed-in person confirms their password before seeing it.
[ConfirmPassword]
public sealed class PayPreviewsController : Controller
{
    private readonly IPayProfileManager _profiles;
    private readonly IPayrollScopeService _scope;
    private readonly PayrollNames _names;
    private readonly PayPreviewService _previews;

    public PayPreviewsController(
        IPayProfileManager profiles,
        IPayrollScopeService scope,
        PayrollNames names,
        PayPreviewService previews)
    {
        _profiles = profiles;
        _scope = scope;
        _names = names;
        _previews = previews;
    }

    [Admin("payroll/employees/preview/{id}", "PayrollPayPreview")]
    public async Task<IActionResult> Index(string id, DateOnly? on)
    {
        if (string.IsNullOrEmpty(id) || await _profiles.FindByIdAsync(id) is not { } profile)
        {
            return NotFound();
        }

        if (!await _scope.AuthorizeAsync(User, PayrollPermissions.ViewPayProfiles, profile.EmployerId))
        {
            return Forbid();
        }

        var model = new PayPreviewViewModel
        {
            ProfileId = profile.ItemId,
            StaffName = await _names.StaffAsync(profile.StaffMemberId),
        };

        if (await _previews.PreviewAsync(profile, on, HttpContext.RequestAborted) is not { } context)
        {
            model.MissingSchedule = true;

            return View(model);
        }

        model.PeriodStart = context.PeriodStart;
        model.PeriodEnd = context.PeriodEnd;
        model.PayDate = context.PayDate;
        model.Currency = context.Currency;
        model.Lines = [.. context.Lines.Select(line => new PayPreviewLine(line, line.PayCodeId is null ? null : context.Code(line.PayCodeId)?.Code))];
        model.Gross = context.Gross;
        model.Net = context.Round(context.Net);
        model.Payments = [.. context.Payments];
        model.Warnings.AddRange(context.Warnings);

        return View(model);
    }
}
