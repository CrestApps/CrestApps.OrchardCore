namespace CrestApps.OrchardCore.OfficeEvaluation.Results;

/// <summary>
/// What the numbers of a campaign can say. Every bound is one-sided and holds with 95% confidence.
/// </summary>
public static class Statistics
{
    /// <summary>
    /// The chance that a bound or a difference is wrong.
    /// </summary>
    public const double Level = 0.05;

    private const int Resamples = 10_000;

    /// <summary>
    /// Returns the chance of at least so many successes.
    /// </summary>
    /// <param name="successes">The successes.</param>
    /// <param name="trials">The trials, which don't depend on each other.</param>
    /// <param name="rate">The chance that one trial succeeds.</param>
    /// <returns>The chance.</returns>
    public static double GetChanceOfAtLeast(int successes, int trials, double rate)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(successes);
        ArgumentOutOfRangeException.ThrowIfLessThan(trials, successes);

        if (successes == 0 || rate >= 1d)
        {
            return 1d;
        }

        if (rate <= 0d)
        {
            return 0d;
        }

        // The ways to choose are a product of fractions that grows too large for many trials, so it is summed up as logarithms.
        var sum = 0d;
        var ways = 0d;

        for (var failures = 0; failures <= trials - successes; failures++)
        {
            if (failures > 0)
            {
                ways += Math.Log(trials - failures + 1) - Math.Log(failures);
            }

            sum += Math.Exp(ways + ((trials - failures) * Math.Log(rate)) + (failures * Math.Log(1d - rate)));
        }

        return Math.Min(sum, 1d);
    }

    /// <summary>
    /// Returns the lowest true rate that fits what was seen (the exact binomial bound).
    /// </summary>
    /// <param name="successes">The successes.</param>
    /// <param name="trials">The trials, which don't depend on each other.</param>
    /// <returns>The rate.</returns>
    public static double GetLowerBound(int successes, int trials)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(successes);
        ArgumentOutOfRangeException.ThrowIfLessThan(trials, successes);

        if (successes == 0)
        {
            return 0d;
        }

        var low = 0d;
        var high = 1d;

        // The chance grows with the rate. Halving sixty times is as exact as a number can be.
        for (var i = 0; i < 60; i++)
        {
            var middle = (low + high) / 2d;

            if (GetChanceOfAtLeast(successes, trials, middle) < Level)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>
    /// Returns the highest true rate of something bad that fits how often it was seen.
    /// </summary>
    /// <param name="events">How often it was seen.</param>
    /// <param name="trials">The trials, which don't depend on each other.</param>
    /// <returns>The rate.</returns>
    public static double GetUpperBound(int events, int trials)
        => 1d - GetLowerBound(trials - events, trials);

    /// <summary>
    /// Returns the lowest rate that fits what was seen when the groups are what doesn't depend on each other: the groups are
    /// drawn again many times, and the rate is the one that 95% of the draws reach. Draws can only show what was seen, so
    /// when nearly everything succeeded they come out too high. The rate is never above the exact bound for so many groups,
    /// with the shares that succeeded added up as if each were one trial.
    /// </summary>
    /// <param name="groups">How many of each group succeeded, and how many there are in it.</param>
    /// <returns>The rate, which is the same every time.</returns>
    public static double GetLowerBoundByGroup(IReadOnlyList<(int Successes, int Trials)> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        if (groups.Count == 0)
        {
            return 0d;
        }

        var random = new Random(17);
        var rates = new double[Resamples];

        for (var i = 0; i < Resamples; i++)
        {
            var successes = 0;
            var trials = 0;

            for (var j = 0; j < groups.Count; j++)
            {
                var (succeeded, tried) = groups[random.Next(groups.Count)];
                successes += succeeded;
                trials += tried;
            }

            rates[i] = (double)successes / trials;
        }

        Array.Sort(rates);

        // The sum of the shares is a whole number when it is that near one.
        var succeededGroups = (int)Math.Floor(groups.Sum(group => (double)group.Successes / group.Trials) + 1e-9);

        return Math.Min(rates[(int)(Resamples * Level)], GetLowerBound(succeededGroups, groups.Count));
    }

    /// <summary>
    /// Returns the chance that as much or more would have changed in one direction if the two versions were equally good (the
    /// exact sign test, two-sided).
    /// </summary>
    /// <param name="lost">The tasks only the earlier version does.</param>
    /// <param name="gained">The tasks only the later version does.</param>
    /// <returns>The chance, which is 1 when nothing changed.</returns>
    public static double CompareChanges(int lost, int gained)
        => Math.Min(1d, 2d * GetChanceOfAtLeast(Math.Max(lost, gained), lost + gained, 0.5));
}
