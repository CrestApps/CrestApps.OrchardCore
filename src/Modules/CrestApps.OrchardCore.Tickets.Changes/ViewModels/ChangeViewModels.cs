using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Changes.ViewModels;

/// <summary>
/// The Change panel of the ticket page.
/// </summary>
public class ChangePanelViewModel
{
    /// <summary>
    /// Gets or sets the change's ticket.
    /// </summary>
    public string TicketId { get; set; }

    /// <summary>
    /// Gets or sets the change.
    /// </summary>
    public ChangePart Part { get; set; }

    /// <summary>
    /// Gets or sets whether the person may move the change.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets whether the person may make a standard change template of the change, which was approved.
    /// </summary>
    public bool CanMakeTemplate { get; set; }

    /// <summary>
    /// Gets or sets the states the person may move it to.
    /// </summary>
    public IReadOnlyList<ChangeState> Moves { get; set; } = [];

    /// <summary>
    /// Gets or sets the other changes planned at the same time on the same configuration items.
    /// </summary>
    public IReadOnlyList<ChangeOverlap> Overlaps { get; set; } = [];
}

/// <summary>
/// The Change card of the ticket editor.
/// </summary>
public class ChangePartEditViewModel
{
    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    public ChangeType Type { get; set; } = ChangeType.Normal;

    /// <summary>
    /// Gets or sets whether the change is submitted.
    /// </summary>
    [BindNever]
    public bool Submitted { get; set; }

    /// <summary>
    /// Gets or sets whether the type can't change: once the change is submitted, and for a template the person may not
    /// edit.
    /// </summary>
    [BindNever]
    public bool TypeLocked { get; set; }

    /// <summary>
    /// Gets or sets whether the reason, impact, plans and risk answers can't change: once the change is submitted, for a
    /// standard change made from a template, whose plan is the template's, and for a template the person may not edit.
    /// </summary>
    [BindNever]
    public bool PlanLocked { get; set; }

    /// <summary>
    /// Gets or sets whether the planned window can no longer change: once the change is submitted.
    /// </summary>
    [BindNever]
    public bool WindowLocked { get; set; }

    /// <summary>
    /// Gets or sets the impact.
    /// </summary>
    public string Impact { get; set; }

    /// <summary>
    /// Gets or sets the reason.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the implementation plan.
    /// </summary>
    public string ImplementationPlan { get; set; }

    /// <summary>
    /// Gets or sets the back-out plan.
    /// </summary>
    public string BackoutPlan { get; set; }

    /// <summary>
    /// Gets or sets the test plan.
    /// </summary>
    public string TestPlan { get; set; }

    /// <summary>
    /// Gets or sets the planned start, in the site's time zone.
    /// </summary>
    public DateTime? PlannedStart { get; set; }

    /// <summary>
    /// Gets or sets the planned end, in the site's time zone.
    /// </summary>
    public DateTime? PlannedEnd { get; set; }

    /// <summary>
    /// Gets or sets whether the change is a standard change template.
    /// </summary>
    public bool IsTemplate { get; set; }

    /// <summary>
    /// Gets or sets whether the template switch is shown: to people who manage or approve changes, for a draft.
    /// </summary>
    [BindNever]
    public bool ShowTemplate { get; set; }

    /// <summary>
    /// Gets or sets whether the person may turn the template switch: on when they may approve changes and wrote none of
    /// the plan, and off always.
    /// </summary>
    [BindNever]
    public bool CanChangeTemplate { get; set; }

    /// <summary>
    /// Gets or sets the risk questionnaire.
    /// </summary>
    [BindNever]
    public IReadOnlyList<ChangeRiskQuestion> Questions { get; set; } = [];

    /// <summary>
    /// Gets or sets the answers, by question key.
    /// </summary>
    public Dictionary<string, string> Answers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// A row of the change list.
/// </summary>
public sealed class ChangeRow
{
    /// <summary>
    /// Gets or sets the change's ticket.
    /// </summary>
    public ContentItem Ticket { get; set; }

    /// <summary>
    /// Gets or sets the change.
    /// </summary>
    public ChangePart Change { get; set; }

    /// <summary>
    /// Gets or sets the ticket.
    /// </summary>
    public TicketPart Part { get; set; }

    /// <summary>
    /// Gets or sets whether the list shows standard change templates.
    /// </summary>
    public bool IsTemplateList { get; set; }

    /// <summary>
    /// Gets or sets whether the person may make changes from templates.
    /// </summary>
    public bool CanManage { get; set; }
}

/// <summary>
/// The change list and the standard change template list.
/// </summary>
public class ChangesListViewModel
{
    /// <summary>
    /// Gets or sets the search text, a number or words of the subject.
    /// </summary>
    public string Q { get; set; }

    /// <summary>
    /// Gets or sets the state filter.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the type filter.
    /// </summary>
    public string Type { get; set; }

    /// <summary>
    /// Gets or sets whether the list shows standard change templates.
    /// </summary>
    [BindNever]
    public bool Templates { get; set; }

    /// <summary>
    /// Gets or sets the change ticket types a person may open a change of.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> ChangeTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }
}
