namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// A swimlane: the row of a board that holds the cards with one value of the swimlane field.
/// </summary>
/// <param name="Key">The value, such as a user id; empty for the cards with none.</param>
/// <param name="Name">The row's name.</param>
public sealed record BoardLane(string Key, string Name);
