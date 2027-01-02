using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Tickets.Changes.ViewModels;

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
