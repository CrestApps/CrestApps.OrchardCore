namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// One choice of the scheduler: who was let go on, from where.
/// </summary>
/// <param name="Actor">The actor.</param>
/// <param name="Point">The yield point it went on from, or <c>start</c>.</param>
/// <param name="IsBlocked">Whether it then waited for something another actor held, and never came to a next yield point
/// by itself.</param>
public sealed record ScheduleStep(string Actor, string Point, bool IsBlocked = false)
{
    /// <inheritdoc/>
    public override string ToString()
        => IsBlocked ? $"{Actor} from {Point} (blocked)" : $"{Actor} from {Point}";
}
