namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// Something that keeps a project from closing.
/// </summary>
/// <param name="Code">The blocker, one of <see cref="ProjectsConstants.CloseBlockers"/> or another module's code.</param>
/// <param name="Message">What it is, for people.</param>
/// <param name="Count">How many records block.</param>
public sealed record ProjectCloseBlocker(string Code, string Message, int Count);
