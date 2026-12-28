using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;

/// <summary>
/// The settings of time approval (<b>Settings &gt; Time Approval</b>).
/// </summary>
public sealed class TimeApprovalSettings
{
    /// <summary>
    /// Gets or sets the pay code approved time is paid under, or <see langword="null"/> to give payroll no pay inputs.
    /// </summary>
    public string PayCodeId { get; set; }
}

/// <summary>
/// Who took the pay inputs of a time approval, kept on it.
/// </summary>
public sealed class TimeApprovalPayInputState
{
    /// <summary>
    /// Gets or sets the pay run or export that took them, or <see langword="null"/>.
    /// </summary>
    public string ConsumerId { get; set; }
}

/// <summary>
/// Hands approved time to payroll: with a pay code chosen in the settings, each approved day of a
/// person with a pay profile becomes a pay input of the hours of their Payable stages. People whose time a time clock
/// keeps are paid from their timesheets, so they get none here.
/// </summary>
internal sealed class TimeApprovalPayInputSource : IPayInputSource
{
    /// <summary>
    /// The source kind of the pay inputs.
    /// </summary>
    public const string Kind = TimeTrackerConstants.ApprovalSubjectKind;

    private const string PayableCategory = "Payable";

    private readonly ISession _session;
    private readonly TimeApprovalStore _approvals;
    private readonly ITimeTrackerService _tracker;
    private readonly ITimeStageManager _stages;
    private readonly ITimeCategoryManager _categories;
    private readonly IPayProfileManager _profiles;
    private readonly ISiteService _siteService;

    public TimeApprovalPayInputSource(
        ISession session,
        TimeApprovalStore approvals,
        ITimeTrackerService tracker,
        ITimeStageManager stages,
        ITimeCategoryManager categories,
        IPayProfileManager profiles,
        ISiteService siteService)
    {
        _session = session;
        _approvals = approvals;
        _tracker = tracker;
        _stages = stages;
        _categories = categories;
        _profiles = profiles;
        _siteService = siteService;
    }

    public string SourceKind => Kind;

    public async Task<IReadOnlyList<PayInput>> GetInputsAsync(PayInputQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var payCodeId = (await _siteService.GetSettingsAsync<TimeApprovalSettings>())?.PayCodeId;

        if (string.IsNullOrEmpty(payCodeId))
        {
            return [];
        }

        var approved = new[] { nameof(TimeApprovalStatus.Approved), nameof(TimeApprovalStatus.Posted) };
        var search = _session.Query<TimeApproval, TimeApprovalIndex>(index => index.Status.IsIn(approved) && index.StaffMemberId != null, collection: TimeTrackerConstants.CollectionName);

        if (query.StaffMemberIds is { Count: > 0 } staffIds)
        {
            var ids = staffIds.ToArray();

            search = search.Where(index => index.StaffMemberId.IsIn(ids));
        }

        if (query.PeriodStart is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

            search = search.Where(index => index.PeriodEnd >= start);
        }

        if (query.PeriodEnd is { } to)
        {
            var end = to.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

            search = search.Where(index => index.PeriodStart <= end);
        }

        var payable = await PayableStagesAsync(cancellationToken);
        var inputs = new List<PayInput>();

        foreach (var approval in await search.ListAsync(cancellationToken))
        {
            var consumed = approval.TryGet<TimeApprovalPayInputState>(out var state) && !string.IsNullOrEmpty(state.ConsumerId);

            if (consumed && !query.IncludeConsumed)
            {
                continue;
            }

            var profile = (await _profiles.ListByStaffMemberAsync(approval.StaffMemberId, cancellationToken))
                .FirstOrDefault(candidate => string.IsNullOrEmpty(query.EmployerId) || candidate.EmployerId == query.EmployerId);

            if (profile is null || (!string.IsNullOrEmpty(query.PayScheduleId) && profile.PayScheduleId != query.PayScheduleId))
            {
                continue;
            }

            var entries = (await _tracker.ListAsync(new TimeEntryQuery { UserIds = [approval.UserId], FromUtc = approval.PeriodStartUtc, ToUtc = approval.PeriodEndUtc }, cancellationToken))
                .Where(entry => entry.ApprovalId == approval.ItemId && entry.EndUtc is not null && entry.Source != TimeTrackerConstants.Sources.TimeOff)
                .ToList();

            // Time a clock keeps is paid from that clock's timesheets. Time off, which has its own pay inputs, says nothing about
            // how the rest of the week is paid.
            if (entries.Any(entry => entry.ManagedBy is not null))
            {
                continue;
            }

            foreach (var day in entries
                .Where(entry => payable is null || payable.Contains(entry.StageId ?? string.Empty))
                .GroupBy(entry => TimeApprovalDays.DayOf(entry.StartUtc, approval.TimeZoneId))
                .OrderBy(group => group.Key))
            {
                inputs.Add(new PayInput
                {
                    SourceKind = Kind,
                    SourceId = approval.ItemId,
                    StaffMemberId = approval.StaffMemberId,
                    StaffMemberName = approval.UserName,
                    PayScheduleId = profile.PayScheduleId,
                    PeriodStart = approval.PeriodStart,
                    PeriodEnd = approval.PeriodEnd,
                    PayCodeId = payCodeId,
                    Date = day.Key,
                    Hours = Math.Round((decimal)day.Sum(entry => (entry.EndUtc.Value - entry.StartUtc).TotalMinutes) / 60m, 2, MidpointRounding.AwayFromZero),
                    Consumed = consumed,
                });
            }
        }

        return inputs;
    }

    public Task MarkConsumedAsync(string consumerId, IReadOnlyCollection<string> sourceIds, CancellationToken cancellationToken = default)
        => SetConsumerAsync(sourceIds, consumerId, cancellationToken);

    public Task ReleaseAsync(string consumerId, IReadOnlyCollection<string> sourceIds, CancellationToken cancellationToken = default)
        => SetConsumerAsync(sourceIds, null, cancellationToken, consumerId);

    private async Task SetConsumerAsync(IReadOnlyCollection<string> sourceIds, string consumerId, CancellationToken cancellationToken, string releasedBy = null)
    {
        foreach (var id in sourceIds ?? [])
        {
            if (await _approvals.FindByIdAsync(id, cancellationToken) is not { } approval)
            {
                continue;
            }

            var state = approval.TryGet<TimeApprovalPayInputState>(out var saved) ? saved : new TimeApprovalPayInputState();

            // A consumer gives back only what it took.
            if (releasedBy is not null && !string.Equals(state.ConsumerId, releasedBy, StringComparison.Ordinal))
            {
                continue;
            }

            state.ConsumerId = consumerId;
            approval.Put(state);
            await _approvals.UpdateAsync(approval, cancellationToken);
        }
    }

    // The stages that count toward the Payable category, or null when there is no Payable category (all time is paid).
    private async Task<HashSet<string>> PayableStagesAsync(CancellationToken cancellationToken)
    {
        var category = (await _categories.GetAllAsync(cancellationToken))
            .FirstOrDefault(candidate => string.Equals(candidate.Code, PayableCategory, StringComparison.OrdinalIgnoreCase) || string.Equals(candidate.Name, PayableCategory, StringComparison.OrdinalIgnoreCase));

        if (category is null)
        {
            return null;
        }

        return [.. (await _stages.GetAllAsync(cancellationToken)).Where(stage => stage.CategoryIds.Contains(category.ItemId, StringComparer.Ordinal)).Select(stage => stage.ItemId)];
    }
}

/// <summary>
/// Edits <b>Settings &gt; Time Approval</b>: the pay code approved time is paid under.
/// </summary>
internal sealed class TimeApprovalSettingsDisplayDriver : SiteDisplayDriver<TimeApprovalSettings>
{
    private static readonly LocalizationSource _payInputsSource = LocalizationSource.Create<TimeApprovalSettingsDisplayDriver>("Pay inputs");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IPayCodeManager _payCodes;

    internal readonly IStringLocalizer S;

    public TimeApprovalSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IPayCodeManager payCodes,
        IStringLocalizer<TimeApprovalSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _payCodes = payCodes;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => TimeTrackerConstants.ApprovalSettingsGroupId;

    public override async Task<IDisplayResult> EditAsync(ISite site, TimeApprovalSettings settings, BuildEditorContext context)
    {
        var codes = await _payCodes.ListEnabledAsync();

        return Initialize<TimeApprovalSettingsViewModel>("TimeApprovalSettings_Edit", model =>
        {
            model.PayCodeId = settings.PayCodeId;
            model.PayCodes = [.. codes.Select(code => new SelectListItem($"{code.Code} {code.Name}", code.ItemId, code.ItemId == settings.PayCodeId))];
        }).Location(l => l.Zone("Content", "1").Card(_payInputsSource, "10"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TimeTrackerPermissions.ManageTimeTrackerSettings))
        .OnGroup(SettingsGroupId);
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, TimeApprovalSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TimeTrackerPermissions.ManageTimeTrackerSettings))
        {
            return null;
        }

        var model = new TimeApprovalSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.PayCodeId = string.IsNullOrWhiteSpace(model.PayCodeId) ? null : model.PayCodeId;

        return await EditAsync(site, settings, context);
    }
}

/// <summary>
/// The form of <b>Settings &gt; Time Approval</b>.
/// </summary>
public class TimeApprovalSettingsViewModel
{
    /// <summary>
    /// Gets or sets the pay code approved time is paid under; empty for no pay inputs.
    /// </summary>
    public string PayCodeId { get; set; }

    /// <summary>
    /// Gets or sets the pay codes to choose from.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public IList<SelectListItem> PayCodes { get; set; } = [];
}
