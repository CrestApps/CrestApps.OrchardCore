using CrestApps.Core.Services;
using CrestApps.OrchardCore.Psa.Models;
using CrestApps.OrchardCore.Psa.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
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

namespace CrestApps.OrchardCore.Psa.Drivers;

/// <summary>
/// Settings > PSA: the Time Tracker stage each desk's ticket time starts in, and the default time approval period.
/// </summary>
internal sealed class PsaSettingsDisplayDriver : SiteDisplayDriver<PsaSettings>
{
    private static readonly LocalizationSource _timeApprovalSource = LocalizationSource.Create<PsaSettingsDisplayDriver>("Time approval");
    private static readonly LocalizationSource _defaultStagePerDeskSource = LocalizationSource.Create<PsaSettingsDisplayDriver>("Default stage per desk");

    private readonly ICatalog<TicketDesk> _desks;
    private readonly ITimeStageManager _stages;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public PsaSettingsDisplayDriver(
        ICatalog<TicketDesk> desks,
        ITimeStageManager stages,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<PsaSettingsDisplayDriver> stringLocalizer)
    {
        _desks = desks;
        _stages = stages;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => PsaConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, PsaSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<PsaSettingsViewModel>("PsaSettings_Edit", model =>
            {
                model.TimeApprovalPeriod = settings.TimeApprovalPeriod;
            }).Location(l => l.Zone("Content", "1").Card(_timeApprovalSource, "1"))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, PsaPermissions.ManagePsaSettings))
            .OnGroup(SettingsGroupId),
            Initialize<PsaSettingsViewModel>("PsaDeskStages_Edit", async model =>
            {
                model.Stages = [.. (await _stages.GetAllAsync())
                    .Where(stage => stage.Enabled)
                    .OrderBy(stage => stage.Position)
                    .Select(stage => new SelectListItem(stage.Name, stage.ItemId))];
                model.Desks = [.. (await _desks.GetAllAsync())
                    .OrderBy(desk => desk.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(desk => new PsaDeskStageViewModel
                    {
                        DeskId = desk.ItemId,
                        DeskName = desk.Name,
                        StageId = settings.DefaultStageByDesk.GetValueOrDefault(desk.ItemId),
                    })];
            }).Location(l => l.Zone("Content", "2").Card(_defaultStagePerDeskSource, "2"))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, PsaPermissions.ManagePsaSettings))
            .OnGroup(SettingsGroupId));

    public override async Task<IDisplayResult> UpdateAsync(ISite site, PsaSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, PsaPermissions.ManagePsaSettings))
        {
            return null;
        }

        var model = new PsaSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var desks = (await _desks.GetAllAsync()).Select(desk => desk.ItemId).ToHashSet(StringComparer.Ordinal);
        var stages = (await _stages.GetAllAsync()).Select(stage => stage.ItemId).ToHashSet(StringComparer.Ordinal);
        var byDesk = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var row in model.Desks ?? [])
        {
            if (string.IsNullOrEmpty(row.DeskId) || !desks.Contains(row.DeskId) || string.IsNullOrEmpty(row.StageId))
            {
                continue;
            }

            if (!stages.Contains(row.StageId))
            {
                context.Updater.ModelState.AddModelError($"{Prefix}.{nameof(model.Desks)}", S["Choose a stage that exists in the time tracker."]);

                continue;
            }

            byDesk[row.DeskId] = row.StageId;
        }

        settings.DefaultStageByDesk = byDesk;

        if (Enum.IsDefined(model.TimeApprovalPeriod))
        {
            settings.TimeApprovalPeriod = model.TimeApprovalPeriod;
        }

        return Edit(site, settings, context);
    }
}
