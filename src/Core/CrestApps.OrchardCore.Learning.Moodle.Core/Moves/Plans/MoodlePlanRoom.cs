using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;

/// <summary>
/// Whether one limit of this site's plan has room for a move.
/// </summary>
/// <param name="Title">What is limited.</param>
/// <param name="Needed">How much this site would have after the move.</param>
/// <param name="Limit">How much the plan allows today.</param>
/// <param name="Consequence">What happens without more room, or <see langword="null"/> when there is enough.</param>
public sealed record MoodlePlanRoom(LocalizedString Title, long Needed, long Limit, LocalizedString Consequence)
{
    /// <summary>
    /// Gets whether the plan has enough room.
    /// </summary>
    public bool Fits => Consequence is null;
}
