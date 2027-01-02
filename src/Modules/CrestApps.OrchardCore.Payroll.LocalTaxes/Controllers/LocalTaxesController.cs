using CrestApps.OrchardCore.Geo.Services;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
using CrestApps.OrchardCore.Payroll.LocalTaxes.ViewModels;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Controllers;

/// <summary>
/// The page that looks up a person's home and work address and suggests their local tax codes. Nothing is looked up until
/// the person at the page asks, and no code is used until they confirm it.
/// </summary>
[Admin]
// Pay is private: the signed-in person confirms their password before seeing it.
[ConfirmPassword]
public sealed class LocalTaxesController : Controller
{
    private readonly IPayProfileManager _profiles;
    private readonly IPayProfileService _service;
    private readonly DefaultPayProfileService _recorder;
    private readonly IPayrollScopeService _scope;
    private readonly IStaffMemberManager _staff;
    private readonly LocalTaxSuggestionService _suggestions;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public LocalTaxesController(
        IPayProfileManager profiles,
        IPayProfileService service,
        DefaultPayProfileService recorder,
        IPayrollScopeService scope,
        IStaffMemberManager staff,
        LocalTaxSuggestionService suggestions,
        ILocalClock localClock,
        IClock clock,
        INotifier notifier,
        IHtmlLocalizer<LocalTaxesController> htmlLocalizer,
        IStringLocalizer<LocalTaxesController> stringLocalizer)
    {
        _profiles = profiles;
        _service = service;
        _recorder = recorder;
        _scope = scope;
        _staff = staff;
        _suggestions = suggestions;
        _localClock = localClock;
        _clock = clock;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Shows the addresses that would be looked up.
    /// </summary>
    /// <param name="id">The pay profile.</param>
    [Admin("payroll/employees/local-taxes/{id}", "PayrollLocalTaxesIndex")]
    public async Task<IActionResult> Index(string id)
    {
        var (profile, refusal) = await FindAsync(id);

        return refusal ?? View(await BuildAsync(profile, new LocalTaxesViewModel()));
    }

    /// <summary>
    /// Looks up the addresses.
    /// </summary>
    /// <param name="id">The pay profile.</param>
    [HttpPost]
    [Admin("payroll/employees/local-taxes/{id}", "PayrollLocalTaxesIndex")]
    [ActionName(nameof(Index))]
    public async Task<IActionResult> LookUp(string id)
    {
        var (profile, refusal) = await FindAsync(id);

        if (refusal is not null)
        {
            return refusal;
        }

        var model = new LocalTaxesViewModel();

        await TryUpdateModelAsync(model);

        return View(nameof(Index), await LookUpAsync(profile, model));
    }

    /// <summary>
    /// Adds certificates with the codes the person confirmed.
    /// </summary>
    /// <param name="id">The pay profile.</param>
    [HttpPost]
    [Admin("payroll/employees/local-taxes/{id}/apply", "PayrollLocalTaxesApply")]
    public async Task<IActionResult> Apply(string id)
    {
        var (profile, refusal) = await FindAsync(id);

        if (refusal is not null)
        {
            return refusal;
        }

        var model = new LocalTaxesViewModel();

        await TryUpdateModelAsync(model);

        var codes = (model.Codes ?? []).Select(code => code?.Split('|')).Where(parts => parts is { Length: 3 }).Select(parts => (parts[0], parts[1], parts[2])).Distinct().ToList();

        if (codes.Count == 0)
        {
            ModelState.AddModelError(nameof(model.Codes), S["Mark the codes to use."]);
        }

        if (model.EffectiveFrom is null)
        {
            ModelState.AddModelError(nameof(model.EffectiveFrom), S["Give the day the codes start."]);
        }

        if (ModelState.IsValid)
        {
            if (await _suggestions.ApplyAsync(profile, codes, model.EffectiveFrom.Value, User.Identity?.Name, _clock.UtcNow, HttpContext.RequestAborted) > 0)
            {
                await _profiles.UpdateAsync(profile);
                await _recorder.TellAsync(profile, PayProfileChangeKind.ElectionAdded, S["Local tax codes confirmed on the local taxes page"], HttpContext.RequestAborted);
                await _notifier.SuccessAsync(H["The tax elections have been added."]);

                return LocalRedirect(EditUrl(profile.ItemId));
            }

            ModelState.AddModelError(nameof(model.Codes), S["A code isn't in the tax rules of that day, or the person has no certificate of the state on it. Nothing was changed."]);
        }

        return View(nameof(Index), await LookUpAsync(profile, model));
    }

    private string EditUrl(string id)
        => Url.Action("Edit", "PayProfiles", new { area = PayrollConstants.Features.Payroll, id });

    private async Task<LocalTaxesViewModel> LookUpAsync(EmployeePayProfile profile, LocalTaxesViewModel model)
    {
        await BuildAsync(profile, model);

        try
        {
            model.Lookup = await _suggestions.LookUpAsync(profile, model.EffectiveFrom.Value, HttpContext.RequestAborted);
        }
        catch (GeoProviderException)
        {
            ModelState.AddModelError(string.Empty, S["The Census Bureau's geocoder can't be reached now. Try again later, or enter the codes on the pay profile yourself."]);
        }

        return model;
    }

    private async Task<LocalTaxesViewModel> BuildAsync(EmployeePayProfile profile, LocalTaxesViewModel model)
    {
        model.EffectiveFrom ??= DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        model.ProfileId = profile.ItemId;
        model.StaffName = (await _staff.FindByIdAsync(profile.StaffMemberId))?.DisplayName;
        model.Addresses = await _suggestions.GetAddressesAsync(profile, model.EffectiveFrom.Value, HttpContext.RequestAborted);

        return model;
    }

    private async Task<(EmployeePayProfile Profile, IActionResult Refusal)> FindAsync(string id)
    {
        if (string.IsNullOrEmpty(id) || await _profiles.FindByIdAsync(id) is not { } profile)
        {
            return (null, NotFound());
        }

        return await _scope.AuthorizeAsync(User, PayrollPermissions.ManagePayProfiles, profile.EmployerId)
            && await _service.MayChangePayOfAsync(User, profile.StaffMemberId, HttpContext.RequestAborted)
                ? (profile, null)
                : (null, Forbid());
    }
}
