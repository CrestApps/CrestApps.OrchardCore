namespace CrestApps.OrchardCore.Boards.Core.Services;

/// <summary>
/// What a card dropped on a column does, and the status it gets or the statuses to choose from.
/// </summary>
/// <param name="Kind">What the drop does.</param>
/// <param name="StatusId">The status the record gets, or is already in.</param>
/// <param name="Choices">The statuses to choose from.</param>
public sealed record BoardTarget(BoardTargetKind Kind, string StatusId = null, IReadOnlyList<string> Choices = null);
