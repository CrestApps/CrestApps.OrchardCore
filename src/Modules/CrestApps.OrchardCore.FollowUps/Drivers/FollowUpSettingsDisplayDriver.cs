using System.Globalization;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.FollowUps.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.FollowUps.Drivers;

/// <summary>
/// Settings &gt; Follow-ups: a card per registered kind of follow-up with whether it is on, its schedule and its send
/// window.
/// </summary>
public sealed class FollowUpSettingsDisplayDriver : SiteDisplayDriver<FollowUpSettings>
{
    private const string TimeFormat = "hh\\:mm";

    private readonly IFollowUpKindCatalog _kinds;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly FollowUpSendWindowService _sendWindows;
    private readonly INotifier _notifier;
    private readonly IClock _clock;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly FollowUpsUiOptions _uiOptions;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="kinds">The registered kinds.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="sendWindows">Finds when a send window opens.</param>
    /// <param name="notifier">The notifier, for a send window that never opens.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localizerFactory">The localizer factory, for the kinds' names.</param>
    /// <param name="uiOptions">What the pages can offer.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FollowUpSettingsDisplayDriver(
        IFollowUpKindCatalog kinds,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        FollowUpSendWindowService sendWindows,
        INotifier notifier,
        IClock clock,
        IStringLocalizerFactory localizerFactory,
        IOptions<FollowUpsUiOptions> uiOptions,
        IHtmlLocalizer<FollowUpSettingsDisplayDriver> htmlLocalizer,
        IStringLocalizer<FollowUpSettingsDisplayDriver> stringLocalizer)
    {
        _kinds = kinds;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _sendWindows = sendWindows;
        _notifier = notifier;
        _clock = clock;
        _localizerFactory = localizerFactory;
        _uiOptions = uiOptions.Value;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId => FollowUpsConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, FollowUpSettings settings, BuildEditorContext context)
    {
        var kinds = _kinds.List();

        if (kinds.Count == 0)
        {
            return View("FollowUpSettingsEmpty_Edit", settings)
                .Location(l => l.Zone("Content", "1").Card(LocalizationSource.Create<FollowUpSettingsDisplayDriver>("Kinds of follow-up"), "10"))
                .RenderWhen(CanManageAsync)
                .OnGroup(SettingsGroupId);
        }

        var results = new List<IDisplayResult>();
        var position = 10;

        foreach (var kind in kinds)
        {
            var current = FollowUpKindCatalog.Resolve(kind, settings);

            results.Add(Initialize<FollowUpKindSettingsViewModel>("FollowUpKindSettings_Edit", model =>
                {
                    model.KindName = kind.Name;
                    model.Description = kind.Description is null ? null : _localizerFactory.Localize(kind.Description).Value;
                    model.DefaultSchedule = FollowUpOffsets.Format(kind.DefaultOffsets);
                    model.CanUseBusinessHours = _uiOptions.BusinessHoursEnabled;
                    model.Enabled = current.Enabled;
                    model.Schedule = FollowUpOffsets.Format(current.Offsets);
                    model.SendFrom = FormatTime(current.SendWindow?.From);
                    model.SendUntil = FormatTime(current.SendWindow?.To);
                    model.HoursScheduleId = current.SendWindow?.HoursScheduleId;
                })
                .Prefix(KindPrefix(kind))
                .Differentiator(kind.Name)
                .Location(l => l.Zone("Content", "1").Card(KindName(kind), position.ToString(CultureInfo.InvariantCulture)))
                .RenderWhen(CanManageAsync)
                .OnGroup(SettingsGroupId));

            position += 10;
        }

        return Combine(results);
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, FollowUpSettings settings, UpdateEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        settings.Kinds ??= new Dictionary<string, FollowUpKindSettings>(StringComparer.OrdinalIgnoreCase);

        foreach (var kind in _kinds.List())
        {
            var prefix = KindPrefix(kind);
            var model = new FollowUpKindSettingsViewModel();

            await context.Updater.TryUpdateModelAsync(model, prefix);

            if (!FollowUpOffsets.TryParse(model.Schedule, out var offsets))
            {
                context.Updater.ModelState.AddModelError(prefix + "." + nameof(model.Schedule), S["Write the schedule as days after the start, separated by commas, such as 2, 5, 10; use h for hours, such as 4h. At most {0} steps of up to a year.", FollowUpOffsets.MaxSteps]);
            }

            if (!TryParseTime(model.SendFrom, out var from))
            {
                context.Updater.ModelState.AddModelError(prefix + "." + nameof(model.SendFrom), S["Write the time sending starts as hours and minutes, such as 09:00."]);
            }

            if (!TryParseTime(model.SendUntil, out var to))
            {
                context.Updater.ModelState.AddModelError(prefix + "." + nameof(model.SendUntil), S["Write the time sending stops as hours and minutes, such as 17:00."]);
            }

            var saved = settings.Kinds.FirstOrDefault(entry => string.Equals(entry.Key, kind.Name, StringComparison.OrdinalIgnoreCase));

            if (saved.Key is not null && !string.Equals(saved.Key, kind.Name, StringComparison.Ordinal))
            {
                settings.Kinds.Remove(saved.Key);
            }

            settings.Kinds[kind.Name] = new FollowUpKindSettings
            {
                Enabled = model.Enabled,
                Offsets = [.. offsets],
                SendWindow = new FollowUpSendWindow
                {
                    From = from,
                    To = to,
                    HoursScheduleId = _uiOptions.BusinessHoursEnabled
                        ? (string.IsNullOrWhiteSpace(model.HoursScheduleId) ? null : model.HoursScheduleId.Trim())
                        : saved.Value?.SendWindow?.HoursScheduleId,
                },
            };
        }

        if (context.Updater.ModelState.IsValid)
        {
            await WarnAboutClosedWindowsAsync(settings);
        }

        return Edit(site, settings, context);
    }

    // The settings are kept: the business hours may be what has to change.
    private async Task WarnAboutClosedWindowsAsync(FollowUpSettings settings)
    {
        var timeZoneId = await _sendWindows.GetTimeZoneIdAsync();

        foreach (var kind in _kinds.List())
        {
            var saved = FollowUpKindCatalog.Resolve(kind, settings);

            if (saved.Enabled && await _sendWindows.NextOpenUtcAsync(_clock.UtcNow, saved.SendWindow, timeZoneId) is null)
            {
                await _notifier.WarningAsync(H["{0}: the send window is never open, because its times and its business hours don't overlap in the next year. Its steps wait until that changes.", KindName(kind)]);
            }
        }
    }

    private string KindPrefix(FollowUpKind kind)
        => Prefix + "." + kind.Name;

    private string KindName(FollowUpKind kind)
        => kind.DisplayName is null ? kind.Name : _localizerFactory.Localize(kind.DisplayName).Value;

    private async Task<bool> CanManageAsync()
        => await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, FollowUpsPermissions.ManageFollowUpSettings);

    private static string FormatTime(TimeSpan? time)
        => time is { } value && value > TimeSpan.Zero ? value.ToString(TimeFormat, CultureInfo.InvariantCulture) : null;

    private static bool TryParseTime(string text, out TimeSpan? time)
    {
        time = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (TimeSpan.TryParseExact(text.Trim(), ["hh\\:mm", "h\\:mm", "hh\\:mm\\:ss"], CultureInfo.InvariantCulture, out var value) &&
            value >= TimeSpan.Zero &&
            value < TimeSpan.FromDays(1))
        {
            time = value == TimeSpan.Zero ? null : value;

            return true;
        }

        return false;
    }
}
