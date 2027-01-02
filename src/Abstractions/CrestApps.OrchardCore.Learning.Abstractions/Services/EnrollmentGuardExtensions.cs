namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Asks several guards at once.
/// </summary>
public static class EnrollmentGuardExtensions
{
    /// <summary>
    /// Returns the first refusal, or <see langword="null"/> when every guard lets the person in.
    /// </summary>
    /// <param name="guards">The guards.</param>
    /// <param name="userId">The person to enroll, or <see langword="null"/> when it isn't known yet.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<EnrollmentRefusal> FindRefusalAsync(this IEnumerable<IEnrollmentGuard> guards, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(guards);

        foreach (var guard in guards)
        {
            if (await guard.CheckAsync(userId, cancellationToken) is { } refusal)
            {
                return refusal;
            }
        }

        return null;
    }
}
