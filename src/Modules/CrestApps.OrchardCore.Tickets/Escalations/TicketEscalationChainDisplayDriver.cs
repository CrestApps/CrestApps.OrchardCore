using CrestApps.Core.Services;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.Tickets.Drivers;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// The row and the editor of an escalation chain: its General card and a card per step.
/// </summary>
internal sealed class TicketEscalationChainDisplayDriver : TicketSettingsDisplayDriverBase<TicketEscalationChain>
{
    private static readonly LocalizationSource _generalSource = LocalizationSource.Create<TicketEscalationChainDisplayDriver>("General");
    private static readonly LocalizationSource _stepsSource = LocalizationSource.Create<TicketEscalationChainDisplayDriver>("Steps");

    private readonly ICatalog<TicketDesk> _desks;
    private readonly IRoleService _roles;

    internal readonly IStringLocalizer S;

    public TicketEscalationChainDisplayDriver(ICatalog<TicketDesk> desks, IRoleService roles, IStringLocalizer<TicketEscalationChainDisplayDriver> stringLocalizer)
    {
        _desks = desks;
        _roles = roles;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string Column => "Desk";

    /// <inheritdoc/>
    public override IDisplayResult Edit(TicketEscalationChain chain, BuildEditorContext context)
        => Combine(
            Initialize<TicketEscalationChainViewModel>("TicketEscalationChainFields_Edit", model => PopulateAsync(chain, model))
                .Location(l => l.Zone("Content", "1").Card(_generalSource, "10")),
            Initialize<TicketEscalationChainViewModel>("TicketEscalationChainSteps_Edit", model => PopulateAsync(chain, model))
                .Location(l => l.Zone("Content", "2").Card(_stepsSource, "20")));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(TicketEscalationChain chain, UpdateEditorContext context)
    {
        var model = new TicketEscalationChainViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        chain.Name = model.Name?.Trim();
        chain.DeskId = string.IsNullOrWhiteSpace(model.DeskId) ? null : model.DeskId.Trim();
        chain.Enabled = model.Enabled;

        // A step keeps its id across edits, so the tickets it ran on still know it; a step with nothing set is dropped.
        chain.Steps = [.. (model.Steps ?? [])
            .Where(step => step.NotifyTeamLead || step.NotifyUserIds?.Count > 0 || step.NotifyRoles?.Count > 0 || !string.IsNullOrWhiteSpace(step.ReassignTeamId) || step.RaisePriority || step.RaiseLevel || !string.IsNullOrWhiteSpace(step.Name))
            .Select(step => new TicketEscalationStep
            {
                Id = string.IsNullOrWhiteSpace(step.Id) ? null : step.Id.Trim(),
                Name = string.IsNullOrWhiteSpace(step.Name) ? null : step.Name.Trim(),
                Trigger = step.Trigger,
                Metric = string.IsNullOrWhiteSpace(step.Metric) ? null : step.Metric,
                NotifyTeamLead = step.NotifyTeamLead,
                NotifyUserIds = [.. (step.NotifyUserIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal)],
                NotifyRoles = [.. (step.NotifyRoles ?? []).Where(role => !string.IsNullOrWhiteSpace(role)).Distinct(StringComparer.OrdinalIgnoreCase)],
                ReassignTeamId = string.IsNullOrWhiteSpace(step.ReassignTeamId) ? null : step.ReassignTeamId.Trim(),
                RaisePriority = step.RaisePriority,
                RaiseLevel = step.RaiseLevel,
            })];

        return Edit(chain, context);
    }

    private async ValueTask PopulateAsync(TicketEscalationChain chain, TicketEscalationChainViewModel model)
    {
        model.Name = chain.Name;
        model.DeskId = chain.DeskId;
        model.Enabled = chain.Enabled;
        model.Steps = [.. (chain.Steps ?? []).Select(step => new TicketEscalationStepViewModel
        {
            Id = step.Id,
            Name = step.Name,
            Trigger = step.Trigger,
            Metric = step.Metric,
            NotifyTeamLead = step.NotifyTeamLead,
            NotifyUserIds = [.. step.NotifyUserIds ?? []],
            NotifyRoles = [.. step.NotifyRoles ?? []],
            ReassignTeamId = step.ReassignTeamId,
            RaisePriority = step.RaisePriority,
            RaiseLevel = step.RaiseLevel,
        })];

        model.Desks = [.. (await _desks.GetAllAsync()).OrderBy(desk => desk.Name, StringComparer.CurrentCultureIgnoreCase).Select(desk => new SelectListItem(desk.Name, desk.ItemId, desk.ItemId == chain.DeskId))];
        model.Metrics =
        [
            new SelectListItem(S["First response"], ServiceLevelMetrics.FirstResponse),
            new SelectListItem(S["Next response"], ServiceLevelMetrics.NextResponse),
            new SelectListItem(S["Resolution"], ServiceLevelMetrics.Resolution),
        ];
        model.Roles = [.. (await _roles.GetRoleNamesAsync()).Order(StringComparer.OrdinalIgnoreCase)];
    }
}

/// <summary>
/// The editor of an escalation chain.
/// </summary>
public class TicketEscalationChainViewModel
{
    public string Name { get; set; }

    public string DeskId { get; set; }

    public bool Enabled { get; set; }

    public List<TicketEscalationStepViewModel> Steps { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Desks { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Metrics { get; set; } = [];

    [BindNever]
    public List<string> Roles { get; set; } = [];
}

/// <summary>
/// A step of the escalation chain editor.
/// </summary>
public class TicketEscalationStepViewModel
{
    public string Id { get; set; }

    public string Name { get; set; }

    public TicketEscalationTrigger Trigger { get; set; }

    public string Metric { get; set; }

    public bool NotifyTeamLead { get; set; }

    public List<string> NotifyUserIds { get; set; } = [];

    public List<string> NotifyRoles { get; set; } = [];

    public string ReassignTeamId { get; set; }

    public bool RaisePriority { get; set; }

    public bool RaiseLevel { get; set; }
}

/// <summary>
/// A step of the escalation chain editor, as one row of its repeater.
/// </summary>
/// <param name="Prefix">The steps' field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The step.</param>
/// <param name="Editor">The chain editor, for its targets and roles.</param>
public sealed record TicketEscalationStepRowEditor(string Prefix, string Key, TicketEscalationStepViewModel Row, TicketEscalationChainViewModel Editor);
