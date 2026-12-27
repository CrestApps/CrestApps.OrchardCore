using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Projects.Drivers;

/// <summary>
/// Shows a project in the list (List and Grid layouts), and its editor in cards: General, Schedule and Team, Phases.
/// </summary>
internal sealed class ProjectDisplayDriver : DisplayDriver<Project>
{
    private static readonly LocalizationSource _budgetSource = LocalizationSource.Create<ProjectDisplayDriver>("Budget");
    private static readonly LocalizationSource _generalSource = LocalizationSource.Create<ProjectDisplayDriver>("General");
    private static readonly LocalizationSource _scheduleAndTeamSource = LocalizationSource.Create<ProjectDisplayDriver>("Schedule and team");
    private static readonly LocalizationSource _phasesSource = LocalizationSource.Create<ProjectDisplayDriver>("Phases");

    private readonly ICatalog<ProjectType> _types;
    private readonly IOpenHoursService _hours;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IProductCurrencyProvider _currencies;
    private readonly ProjectReferenceCheck _references;

    internal readonly IStringLocalizer S;

    public ProjectDisplayDriver(
        ICatalog<ProjectType> types,
        IOpenHoursService hours,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IEnumerable<IProductCurrencyProvider> currencies,
        ProjectReferenceCheck references,
        IStringLocalizer<ProjectDisplayDriver> stringLocalizer)
    {
        _types = types;
        _hours = hours;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;

        // The managed currencies come from Products, when it is on.
        _currencies = currencies.LastOrDefault();
        _references = references;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(Project project, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("Project_Fields_SummaryAdmin", project)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("Project_Status_SummaryAdmin", project)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("Project_Dates_SummaryAdmin", project)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Dates:5"),
            View("Project_Buttons_SummaryAdmin", project).Location("Actions:5"),
            View("Project_ActionsMenu_SummaryAdmin", project).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(Project project, BuildEditorContext context)
        => Combine(
            Editor(project),
            Initialize<ProjectBudgetLinesViewModel>("ProjectBudgetLines_Edit", model =>
            {
                model.ShowThreshold = true;
                model.BudgetThresholdPercent = project.BudgetThresholdPercent;
                model.Currency = project.Currency;
                model.Phases = [.. (project.Phases ?? []).OrderBy(phase => phase.Order).Select(phase => new SelectListItem(phase.Name, phase.Id))];
                model.Lines = ProjectBudgetRows.From(project.BudgetLines);
            }).Location(l => l.Zone("Content", "4").Card(_budgetSource, "40"))
            .RenderWhen(CanEditBudgetAsync));

    private CombinedResult Editor(Project project)
        => Combine(
            Initialize<ProjectViewModel>("ProjectFields_Edit", async model =>
            {
                model.Number = project.Number;
                model.Name = project.Name;
                model.Description = project.Description;
                model.TypeId = project.TypeId;
                model.AccountId = project.AccountId;
                model.BillingMethod = project.BillingMethod;
                model.Currency = project.Currency;
                model.Currencies = await _currencies.GetSelectListAsync(project.Currency);
                model.AgreementId = project.AgreementId;
                model.Health = project.Health;
                model.HealthComment = project.HealthComment;
                model.Types = [.. (await _types.GetAllAsync())
                    .Where(type => type.Active || type.ItemId == project.TypeId)
                    .OrderBy(type => type.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(type => new SelectListItem(type.Name, type.ItemId, type.ItemId == project.TypeId))];

                if (!string.IsNullOrEmpty(project.AccountId) && await _contentManager.GetAsync(project.AccountId, VersionOptions.Latest) is { } account)
                {
                    model.AccountName = account.DisplayText;
                }
            }).Location(l => l.Zone("Content", "1").Card(_generalSource, "10")),
            Initialize<ProjectScheduleTeamViewModel>("ProjectScheduleTeam_Edit", async model =>
            {
                model.StartDate = project.StartDate;
                model.TargetEndDate = project.TargetEndDate;
                model.HoursScheduleId = project.HoursScheduleId;
                model.ManagerUserId = project.ManagerUserId;
                model.TeamUserIds = [.. (project.Team ?? []).Select(member => member.UserId)];
                model.Schedules = [.. (await _hours.ListSchedulesAsync()).Select(schedule => new SelectListItem(schedule.Name, schedule.Id, schedule.Id == project.HoursScheduleId))];
            }).Location(l => l.Zone("Content", "2").Card(_scheduleAndTeamSource, "20")),
            Initialize<ProjectPhasesViewModel>("ProjectPhases_Edit", model =>
            {
                model.Phases = [.. (project.Phases ?? [])
                    .OrderBy(phase => phase.Order)
                    .Select(phase => new ProjectPhaseRow
                    {
                        Id = phase.Id,
                        Name = phase.Name,
                        ParentPhaseId = phase.ParentPhaseId,
                        Order = phase.Order,
                        Completed = phase.Completed,
                    })];
            }).Location(l => l.Zone("Content", "3").Card(_phasesSource, "30")));

    public override async Task<IDisplayResult> UpdateAsync(Project project, UpdateEditorContext context)
    {
        var general = new ProjectViewModel();
        var schedule = new ProjectScheduleTeamViewModel();
        var phases = new ProjectPhasesViewModel();

        await context.Updater.TryUpdateModelAsync(general, Prefix);
        await context.Updater.TryUpdateModelAsync(schedule, Prefix);
        await context.Updater.TryUpdateModelAsync(phases, Prefix);

        project.Name = general.Name;
        project.Description = string.IsNullOrWhiteSpace(general.Description) ? null : general.Description.Trim();
        project.TypeId = string.IsNullOrEmpty(general.TypeId) ? null : general.TypeId;
        await SetReferencesAsync(project, general, context);
        project.BillingMethod = general.BillingMethod;
        project.Currency = general.Currency;
        project.Health = general.Health;
        project.HealthComment = string.IsNullOrWhiteSpace(general.HealthComment) ? null : general.HealthComment.Trim();

        project.StartDate = schedule.StartDate == default ? project.StartDate : schedule.StartDate;
        project.TargetEndDate = schedule.TargetEndDate;
        project.HoursScheduleId = string.IsNullOrEmpty(schedule.HoursScheduleId) ? null : schedule.HoursScheduleId;
        project.ManagerUserId = string.IsNullOrEmpty(schedule.ManagerUserId) ? null : schedule.ManagerUserId;

        var roles = (project.Team ?? []).Where(member => member.UserId is not null).GroupBy(member => member.UserId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First().WorkRoleId, StringComparer.Ordinal);

        project.Team = [.. (schedule.TeamUserIds ?? [])
            .Where(userId => !string.IsNullOrWhiteSpace(userId))
            .Distinct(StringComparer.Ordinal)
            .Select(userId => new ProjectMember { UserId = userId, WorkRoleId = roles.GetValueOrDefault(userId) })];

        var existing = (project.Phases ?? []).ToDictionary(phase => phase.Id, StringComparer.Ordinal);

        if (await CanEditBudgetAsync())
        {
            var budget = new ProjectBudgetLinesViewModel();

            await context.Updater.TryUpdateModelAsync(budget, Prefix);

            // A change order's line belongs to the change order: it is shown, never posted, and kept as stored, so a
            // form opened before the change order was approved can't drop or change it.
            project.BudgetLines =
            [
                .. (project.BudgetLines ?? []).Where(line => !string.IsNullOrEmpty(line.ChangeOrderId)),
                .. ProjectBudgetRows.To(budget.Lines).Where(line => string.IsNullOrEmpty(line.ChangeOrderId)),
            ];
            project.BudgetThresholdPercent = budget.BudgetThresholdPercent;
        }

        project.Phases = [.. (phases.Phases ?? [])
            .Where(row => !string.IsNullOrWhiteSpace(row.Name))
            .Select(row =>
            {
                var phase = !string.IsNullOrEmpty(row.Id) && existing.TryGetValue(row.Id, out var found) ? found : new ProjectPhase { Id = IdGenerator.GenerateId() };

                phase.Name = row.Name.Trim();
                phase.ParentPhaseId = string.IsNullOrEmpty(row.ParentPhaseId) || row.ParentPhaseId == phase.Id ? null : row.ParentPhaseId;
                phase.Order = row.Order;
                phase.Completed = row.Completed;

                return phase;
            })];

        return Edit(project, context);
    }

    // An account or agreement the user may not view is refused on its field and never set, so the form that comes back
    // can't show its name.
    private async Task SetReferencesAsync(Project project, ProjectViewModel model, UpdateEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var accountId = string.IsNullOrWhiteSpace(model.AccountId) ? null : model.AccountId.Trim();
        var agreementId = string.IsNullOrWhiteSpace(model.AgreementId) ? null : model.AgreementId.Trim();

        if (await _references.CheckAccountAsync(user, project.AccountId, accountId) is { } accountError)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.AccountId), accountError);
        }
        else
        {
            project.AccountId = accountId;
        }

        if (await _references.CheckAgreementAsync(user, project.AgreementId, agreementId) is { } agreementError)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.AgreementId), agreementError);
        }
        else
        {
            project.AgreementId = agreementId;
        }
    }

    // The budget is money: only people who may see projects' money edit it.
    private async Task<bool> CanEditBudgetAsync()
        => _httpContextAccessor.HttpContext?.User is { } user && await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ViewProjectFinancials);
}
