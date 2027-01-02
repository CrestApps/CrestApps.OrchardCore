namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// A field a board source can group cards by in swimlanes.
/// </summary>
/// <param name="Name">The field's technical name, kept on the board.</param>
/// <param name="DisplayName">The field's name as people see it.</param>
public sealed record BoardSwimlaneField(string Name, string DisplayName);
