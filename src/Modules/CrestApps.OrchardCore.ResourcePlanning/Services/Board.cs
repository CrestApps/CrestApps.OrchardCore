namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// The planning board: people by time, with their capacity, demand and the work in each column, and the demand for work
/// roles nobody fills yet.
/// </summary>
public sealed class Board
{
    /// <summary>Gets or sets the query it answers.</summary>
    public BoardQuery Query { get; set; }

    /// <summary>Gets or sets the columns, in order.</summary>
    public IReadOnlyList<BoardColumn> Columns { get; set; } = [];

    /// <summary>Gets or sets a row per person.</summary>
    public IReadOnlyList<BoardPersonRow> People { get; set; } = [];

    /// <summary>Gets or sets a row per work role with demand nobody fills yet.</summary>
    public IReadOnlyList<BoardRoleRow> Roles { get; set; } = [];

    /// <summary>Gets or sets whether the people were cut to <see cref="BoardQuery.MaxPeople"/>.</summary>
    public bool Truncated { get; set; }
}
