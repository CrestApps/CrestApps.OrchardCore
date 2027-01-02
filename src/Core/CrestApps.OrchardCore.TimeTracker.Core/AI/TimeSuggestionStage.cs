namespace CrestApps.OrchardCore.TimeTracker.Core.AI;

/// <summary>
/// A time stage a suggestion may choose.
/// </summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Code">Its code.</param>
public sealed record TimeSuggestionStage(string Id, string Name, string Code);
