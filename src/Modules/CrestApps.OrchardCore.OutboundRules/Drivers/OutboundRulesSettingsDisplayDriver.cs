using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.ViewModels;
using CrestApps.OrchardCore.OutboundRules.ViewModels;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.OutboundRules.Drivers;

/// <summary>
/// Edits the site's own values. Each one can only make the rules stricter: the law's own value counts when it is
/// stricter still.
/// </summary>
internal sealed class OutboundRulesSettingsDisplayDriver : SiteDisplayDriver<OutboundRulesSettings>
{
    private static readonly LocalizationSource _hoursSource = LocalizationSource.Create<OutboundRulesSettingsDisplayDriver>("Hours");
    private static readonly LocalizationSource _limitsSource = LocalizationSource.Create<OutboundRulesSettingsDisplayDriver>("Limits");
    private static readonly LocalizationSource _numbersSource = LocalizationSource.Create<OutboundRulesSettingsDisplayDriver>("Numbers shown");
    private static readonly LocalizationSource _purposeSource = LocalizationSource.Create<OutboundRulesSettingsDisplayDriver>("Calls and texts by a person");

    private readonly CallingScheduleChoices _schedules;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly OutboundPurposeClaims _claims;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRulesSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="schedules">The business hours schedules.</param>
    /// <param name="phoneNumbers">The phone number service.</param>
    /// <param name="claims">Lets a user say what calls are for.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundRulesSettingsDisplayDriver(
        CallingScheduleChoices schedules,
        IPhoneNumberService phoneNumbers,
        OutboundPurposeClaims claims,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<OutboundRulesSettingsDisplayDriver> stringLocalizer)
    {
        _schedules = schedules;
        _phoneNumbers = phoneNumbers;
        _claims = claims;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId => OutboundRulesConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(ISite site, OutboundRulesSettings settings, BuildEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, OutboundRulesPermissions.ManageOutboundRules))
        {
            return null;
        }

        return Combine(
            Card("OutboundRulesHours_Edit", _hoursSource, "10"),
            Card("OutboundRulesLimits_Edit", _limitsSource, "20"),
            Initialize<OutboundPurposeViewModel>("OutboundPurpose_Edit", model =>
                _claims.PopulateAsync(model, _httpContextAccessor.HttpContext?.User, settings.HandDialedPurpose))
                .Location(l => l.Zone("Content", "3").Card(_purposeSource, "30"))
                .OnGroup(SettingsGroupId),
            Card("OutboundRulesNumbers_Edit", _numbersSource, "40"));

        IDisplayResult Card(string shapeType, LocalizationSource title, string position)
            => Initialize<OutboundRulesSettingsViewModel>(shapeType, model => PopulateAsync(model, settings))
                .Location(l => l.Zone("Content", position).Card(title, position))
                .OnGroup(SettingsGroupId);
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, OutboundRulesSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, OutboundRulesPermissions.ManageOutboundRules))
        {
            return null;
        }

        var model = new OutboundRulesSettingsViewModel();
        var purpose = new OutboundPurposeViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        await context.Updater.TryUpdateModelAsync(purpose, Prefix, field => field.ContactPurpose);

        Validate(nameof(model.MaximumAttempts), model.MaximumAttempts, 1, 100);
        Validate(nameof(model.AttemptWindowHours), model.AttemptWindowHours, 1, 24 * 90);
        Validate(nameof(model.CallbackRequestDays), model.CallbackRequestDays, 1, 365);
        Validate(nameof(model.RegistryCopyDays), model.RegistryCopyDays, 1, 365);

        if (model.MaximumAbandonmentPercent is < 0 or > 100)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaximumAbandonmentPercent), S["Enter a percentage from 0 to 100."]);
        }

        if (!string.IsNullOrEmpty(model.CallingScheduleId) && (await _schedules.GetAsync()).All(schedule => schedule.Id != model.CallingScheduleId))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.CallingScheduleId), S["Choose a schedule that exists."]);
        }

        var claim = await _claims.ClaimAsync(
            _httpContextAccessor.HttpContext?.User,
            purpose.ContactPurpose,
            new OutboundPurposeClaim(settings.HandDialedPurpose, settings.HandDialedPurposeClaimedBy, null));

        if (claim is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(purpose.ContactPurpose), S["Choose one of the purposes."]);
        }
        else
        {
            settings.HandDialedPurpose = claim.Purpose ?? ConsentPurposes.Marketing;
            settings.HandDialedPurposeClaimedBy = claim.SetBy;
        }

        settings.CallingScheduleId = string.IsNullOrEmpty(model.CallingScheduleId) ? null : model.CallingScheduleId;
        settings.CallingScheduleAtPersonsPlace = model.CallingScheduleAtPersonsPlace;
        settings.MaximumAttempts = model.MaximumAttempts;
        settings.AttemptWindowHours = model.AttemptWindowHours ?? new OutboundRulesSettings().AttemptWindowHours;
        settings.MaximumAbandonmentPercent = model.MaximumAbandonmentPercent;
        settings.StopAppliesToEveryChannel = model.StopAppliesToEveryChannel;
        settings.CallbackRequestDays = model.CallbackRequestDays;
        settings.RegistryCopyDays = model.RegistryCopyDays;
        settings.VerifiedCallerIds = ReadNumbers();

        return await EditAsync(site, settings, context);

        void Validate(string name, int? value, int minimum, int maximum)
        {
            if (value < minimum || value > maximum)
            {
                context.Updater.ModelState.AddModelError(Prefix, name, S["Enter a whole number from {0} to {1}.", minimum, maximum]);
            }
        }

        string[] ReadNumbers()
        {
            var numbers = new List<string>();

            foreach (var line in (model.VerifiedCallerIds ?? string.Empty).Split(['\n', '\r', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var number = PhoneNumberNormalization.ToE164OrTrimmed(line, _phoneNumbers, OutboundRulesConstants.DefaultCountry);

                if (!PhoneNumber.IsE164(number))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.VerifiedCallerIds), S["'{0}' isn't a phone number.", line]);
                }

                numbers.Add(number);
            }

            return [.. numbers.Distinct(StringComparer.Ordinal)];
        }
    }

    private async ValueTask PopulateAsync(OutboundRulesSettingsViewModel model, OutboundRulesSettings settings)
    {
        model.CallingScheduleId = settings.CallingScheduleId;
        model.CallingScheduleAtPersonsPlace = settings.CallingScheduleAtPersonsPlace;
        model.MaximumAttempts = settings.MaximumAttempts;
        model.AttemptWindowHours = settings.AttemptWindowHours;
        model.MaximumAbandonmentPercent = settings.MaximumAbandonmentPercent;
        model.StopAppliesToEveryChannel = settings.StopAppliesToEveryChannel;
        model.CallbackRequestDays = settings.CallbackRequestDays;
        model.RegistryCopyDays = settings.RegistryCopyDays;
        model.VerifiedCallerIds = string.Join('\n', settings.VerifiedCallerIds ?? []);
        model.Schedules =
        [
            new SelectListItem(S["Only the hours of the law"], string.Empty),
            .. (await _schedules.GetAsync()).Select(schedule => new SelectListItem(schedule.Name, schedule.Id)),
        ];
    }
}
