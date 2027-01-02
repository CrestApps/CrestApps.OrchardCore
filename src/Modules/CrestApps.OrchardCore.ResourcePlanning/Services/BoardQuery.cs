using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// What the planning board shows: a range of weeks, how dates are grouped, and the filters.
/// </summary>
public sealed class BoardQuery
{
    /// <summary>The most weeks the board shows.</summary>
    public const int MaxWeeks = 26;

    /// <summary>The most people the board shows.</summary>
    public const int MaxPeople = 500;

    /// <summary>Gets or sets the Monday the board starts on.</summary>
    public DateOnly Start { get; set; }

    /// <summary>Gets or sets how many weeks it shows.</summary>
    public int Weeks { get; set; } = 4;

    /// <summary>Gets or sets how dates are grouped.</summary>
    public BoardGranularity Granularity { get; set; } = BoardGranularity.Week;

    /// <summary>Gets or sets the team people must belong to, or <see langword="null"/>.</summary>
    public string TeamId { get; set; }

    /// <summary>Gets or sets the skill people must hold, or <see langword="null"/>.</summary>
    public string SkillId { get; set; }

    /// <summary>Gets or sets the work role people fill by default and role demands need, or <see langword="null"/>.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the account the work is for, or <see langword="null"/>.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the record the work belongs to (such as a project), or an empty reference.</summary>
    public RecordRef Parent { get; set; }

    /// <summary>Gets the last date shown.</summary>
    public DateOnly End => Start.AddDays((7 * Math.Clamp(Weeks, 1, MaxWeeks)) - 1);
}
