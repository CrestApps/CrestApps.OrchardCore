namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// A small SplitMix64 pseudo-random generator. Unlike <see cref="Random"/>, its sequence is fixed by this code, so the
/// reference data set is the same on every .NET version and machine. Each record seeds its own instance from the data
/// set seed, the record kind and the record index, so any record can be produced on its own, in any order.
/// </summary>
internal struct DeterministicRandom
{
    private const ulong GoldenGamma = 0x9E3779B97F4A7C15UL;

    private ulong _state;

    private DeterministicRandom(ulong state)
    {
        _state = state;
    }

    /// <summary>
    /// Creates the generator for one record.
    /// </summary>
    /// <param name="seed">The data set seed.</param>
    /// <param name="kind">A constant per record kind, so two kinds with the same index draw different values.</param>
    /// <param name="index">The zero-based index of the record within its kind.</param>
    public static DeterministicRandom ForRecord(int seed, int kind, long index)
    {
        var state = Mix(unchecked((ulong)seed * GoldenGamma));
        state = Mix(unchecked(state ^ ((ulong)kind * 0xD1B54A32D192ED03UL)));
        state = Mix(unchecked(state ^ ((ulong)index * 0xAEF17502108EF2D9UL)));

        return new DeterministicRandom(state);
    }

    /// <summary>
    /// Returns the next 64 random bits.
    /// </summary>
    public ulong NextUInt64()
    {
        _state = unchecked(_state + GoldenGamma);

        return Mix(_state);
    }

    /// <summary>
    /// Returns an integer in <c>[0, maxExclusive)</c>.
    /// </summary>
    /// <param name="maxExclusive">The exclusive upper bound; must be positive.</param>
    public int Next(int maxExclusive)
    {
        if (maxExclusive <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxExclusive), maxExclusive, "The upper bound must be positive.");
        }

        return (int)(((NextUInt64() >> 32) * (ulong)maxExclusive) >> 32);
    }

    /// <summary>
    /// Returns an integer in <c>[minInclusive, maxExclusive)</c>.
    /// </summary>
    /// <param name="minInclusive">The inclusive lower bound.</param>
    /// <param name="maxExclusive">The exclusive upper bound; must be greater than <paramref name="minInclusive"/>.</param>
    public int Next(int minInclusive, int maxExclusive)
        => minInclusive + Next(maxExclusive - minInclusive);

    /// <summary>
    /// Returns <see langword="true"/> with the given chance.
    /// </summary>
    /// <param name="percent">The chance in whole percent, 0 to 100.</param>
    public bool Chance(int percent)
        => Next(100) < percent;

    /// <summary>
    /// Returns an index in <c>[0, count)</c> skewed toward the low end (the square of a uniform draw), so a few
    /// records (the large accounts, the busy staff) own many related records, as in real data.
    /// </summary>
    /// <param name="count">The number of candidates; must be positive.</param>
    public int NextSkewed(int count)
    {
        var a = Next(count);
        var b = Next(count);

        return (int)((long)a * b / count);
    }

    /// <summary>
    /// Picks one item of a list.
    /// </summary>
    /// <param name="items">The candidates; must not be empty.</param>
    public T Pick<T>(IReadOnlyList<T> items)
        => items[Next(items.Count)];

    private static ulong Mix(ulong value)
    {
        value = unchecked((value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL);
        value = unchecked((value ^ (value >> 27)) * 0x94D049BB133111EBUL);

        return value ^ (value >> 31);
    }
}
