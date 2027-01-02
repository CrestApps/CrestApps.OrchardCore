using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// The planning board's range and filters, and the board.
/// </summary>
public class ResourcePlanningBoardViewModel
{
    /// <summary>Gets or sets a date in the first week shown, yyyy-MM-dd.</summary>
    public string Start { get; set; }

    /// <summary>Gets or sets how many weeks are shown.</summary>
    public int Weeks { get; set; } = 4;

    /// <summary>Gets or sets how dates are grouped.</summary>
    public BoardGranularity Granularity { get; set; } = BoardGranularity.Week;

    /// <summary>Gets or sets the team shown.</summary>
    public string TeamId { get; set; }

    /// <summary>Gets or sets the skill people must hold.</summary>
    public string SkillId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the account the work is for.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the record the work belongs to, as Kind:Id, one per parent kind picker.</summary>
    public string[] Parents { get; set; } = [];

    /// <summary>Gets or sets the board.</summary>
    [BindNever]
    public Board Board { get; set; }

    /// <summary>Gets or sets whether the user may book hours.</summary>
    [BindNever]
    public bool CanBook { get; set; }

    /// <summary>Gets or sets the teams to choose from.</summary>
    [BindNever]
    public List<SelectListItem> Teams { get; set; } = [];

    /// <summary>Gets or sets the skills to choose from.</summary>
    [BindNever]
    public List<SelectListItem> Skills { get; set; } = [];

    /// <summary>Gets or sets the work roles to choose from.</summary>
    [BindNever]
    public List<SelectListItem> WorkRoles { get; set; } = [];

    /// <summary>Gets or sets the kinds of record work belongs to, for the parent pickers.</summary>
    [BindNever]
    public IReadOnlyList<(string Kind, string DisplayName)> ParentKinds { get; set; } = [];
}
