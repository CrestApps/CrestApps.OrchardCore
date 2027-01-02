namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The page sizes of the projects API.
/// </summary>
public static class ProjectApiPaging
{
    /// <summary>
    /// The most records one page holds.
    /// </summary>
    public const int MaxTake = 200;

    /// <summary>
    /// The page size when none is asked for.
    /// </summary>
    public const int DefaultTake = 50;

    /// <summary>
    /// Gets how many to skip: never less than none.
    /// </summary>
    /// <param name="skip">What was asked for.</param>
    /// <returns>How many to skip.</returns>
    public static int ClampSkip(int? skip) => Math.Max(skip ?? 0, 0);

    /// <summary>
    /// Gets how many to take: the default when none is asked for, and never more than <see cref="MaxTake"/>.
    /// </summary>
    /// <param name="take">What was asked for.</param>
    /// <returns>How many to take.</returns>
    public static int ClampTake(int? take) => Math.Clamp(take ?? DefaultTake, 1, MaxTake);
}
