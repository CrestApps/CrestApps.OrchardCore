namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// Turns people in an hour into batches: about one every five minutes, so that the sending is spread, and none is so
/// large that it takes longer than that.
/// </summary>
/// <param name="PageSize">The people in a batch.</param>
/// <param name="Interval">The time from one batch to the next.</param>
internal readonly record struct MoodleInvitationPace(int PageSize, TimeSpan Interval)
{
    private const int BatchesPerHour = 12;

    /// <summary>
    /// Makes the batches of a pace.
    /// </summary>
    /// <param name="perHour">The people in an hour.</param>
    /// <returns>The batches.</returns>
    public static MoodleInvitationPace Of(int perHour)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(perHour);

        var size = Math.Max(1, perHour / BatchesPerHour);

        return new(size, TimeSpan.FromHours((double)size / perHour));
    }
}
