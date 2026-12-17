using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The Pay card of the pay profile editor: what the person is paid, read from their staff member's Pay card (Staff
/// Compensation), where pay is edited because time clocks, time off and labor costing use it too. It shows the rate or
/// salary in force and the next change, in the employer's currency, with the way to change it; or says what is missing.
/// Pay is private: it needs <see cref="StaffPermissions.ManageStaffPay"/> and a confirmed password, like the Pay card.
/// </summary>
internal sealed class PayProfilePayDisplayDriver : DisplayDriver<EmployeePayProfile>
{
    private static readonly LocalizationSource _paySource = LocalizationSource.Create<PayProfilePayDisplayDriver>("Pay");

    private readonly IStaffDirectory _staff;
    private readonly EmployerStore _employers;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public PayProfilePayDisplayDriver(
        IStaffDirectory staff,
        EmployerStore employers,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        ILocalClock localClock,
        IStringLocalizer<PayProfilePayDisplayDriver> stringLocalizer)
    {
        _staff = staff;
        _employers = employers;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _localClock = localClock;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(EmployeePayProfile profile, BuildEditorContext context)
    {
        // My Pay shows a person their own elections and net pay, not this card.
        if (context.GroupId == PayrollConstants.MyPayEditorGroup)
        {
            return null;
        }

        var httpContext = _httpContextAccessor.HttpContext;
        var model = new PayProfilePayViewModel
        {
            StaffMemberId = profile.StaffMemberId,
            IsContractor = profile.WorkerType == PayWorkerType.Contractor,
        };

        // A new profile opened from the staff member already knows who it is for, so their pay shows before it is saved.
        if (string.IsNullOrEmpty(profile.StaffMemberId))
        {
            model.State = PayProfilePayState.NotSaved;
        }
        else if (httpContext?.User is null || !await _authorizationService.AuthorizeAsync(httpContext.User, StaffPermissions.ManageStaffPay))
        {
            model.State = PayProfilePayState.NotAllowed;
        }
        else
        {
            switch (await StaffPayPrivacy.DecideAsync(httpContext))
            {
                case StaffPayVisibility.Prompt:
                    return Dynamic(StaffPayPrivacy.PromptShape, shape => { shape.ConfirmUrl = StaffPayPrivacy.ConfirmUrl(httpContext); })
                        .Location(l => l.Zone("Content", "1").Card(_paySource, "15"));
                case StaffPayVisibility.Hide:
                    return null;
            }

            await FillAsync(profile, model, context);
        }

        return Initialize<PayProfilePayViewModel>("PayProfilePay_Edit", shape =>
        {
            shape.StaffMemberId = model.StaffMemberId;
            shape.IsContractor = model.IsContractor;
            shape.State = model.State;
            shape.PayBasis = model.PayBasis;
            shape.Amount = model.Amount;
            shape.Since = model.Since;
            shape.NextAmount = model.NextAmount;
            shape.NextFrom = model.NextFrom;
        }).Location(l => l.Zone("Content", "1").Card(_paySource, "15"));
    }

    private async Task FillAsync(EmployeePayProfile profile, PayProfilePayViewModel model, BuildEditorContext context)
    {
        var staff = (await _staff.GetAsync([profile.StaffMemberId])).GetValueOrDefault(profile.StaffMemberId);

        if (staff is null)
        {
            model.State = PayProfilePayState.NoStaffMember;

            return;
        }

        var pay = staff.TryGet<StaffPayRates>(out var rates) ? rates : new StaffPayRates();
        var currency = (string.IsNullOrEmpty(profile.EmployerId) ? null : await _employers.FindByIdAsync(profile.EmployerId))?.Currency;
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        string Money(decimal amount) => string.IsNullOrEmpty(currency)
            ? amount.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)
            : CrestApps.OrchardCore.Currencies.CurrencyScale.FormatForDisplay(amount, currency) + " " + currency;

        model.PayBasis = pay.PayBasis == StaffPayBasis.Salary ? StaffPayBasis.Salary : StaffPayBasis.Hourly;

        // The dated rows that apply: the general hourly rates, or the salaries.
        var rows = model.PayBasis == StaffPayBasis.Salary
            ? pay.Salaries.Select(salary => (salary.EffectiveFrom, Amount: salary.AnnualAmount)).ToList()
            : pay.Rates.Where(rate => string.IsNullOrEmpty(rate.ActivityCodeId)).Select(rate => (rate.EffectiveFrom, Amount: rate.HourlyRate)).ToList();

        var current = rows.Where(row => row.EffectiveFrom <= today).OrderByDescending(row => row.EffectiveFrom).FirstOrDefault();
        var next = rows.Where(row => row.EffectiveFrom > today).OrderBy(row => row.EffectiveFrom).FirstOrDefault();

        if (current != default)
        {
            model.Amount = Money(current.Amount);
            model.Since = current.EffectiveFrom;
        }
        else if (model.PayBasis == StaffPayBasis.Salary && pay.AnnualSalary is { } undated)
        {
            model.Amount = Money(undated);
        }

        if (next != default)
        {
            model.NextAmount = Money(next.Amount);
            model.NextFrom = next.EffectiveFrom;
        }

        model.State = model.Amount is null ? PayProfilePayState.Missing : PayProfilePayState.Shown;
    }
}

/// <summary>
/// What the pay profile's Pay card can show.
/// </summary>
public enum PayProfilePayState
{
    /// <summary>
    /// The pay in force.
    /// </summary>
    Shown,

    /// <summary>
    /// No rate or salary has started yet.
    /// </summary>
    Missing,

    /// <summary>
    /// No staff member is chosen yet.
    /// </summary>
    NotSaved,

    /// <summary>
    /// The viewer may not see pay.
    /// </summary>
    NotAllowed,

    /// <summary>
    /// The staff member no longer exists.
    /// </summary>
    NoStaffMember,
}

/// <summary>
/// The values of the pay profile's Pay card.
/// </summary>
public class PayProfilePayViewModel
{
    public string StaffMemberId { get; set; }

    public bool IsContractor { get; set; }

    public PayProfilePayState State { get; set; }

    public StaffPayBasis PayBasis { get; set; }

    public string Amount { get; set; }

    public DateOnly? Since { get; set; }

    public string NextAmount { get; set; }

    public DateOnly? NextFrom { get; set; }
}
