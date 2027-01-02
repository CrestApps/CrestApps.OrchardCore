using System.Numerics;
using System.Text;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// A random source that gives the same numbers for the same seed on every machine and every version of .NET: xoshiro256**
/// seeded by SplitMix64, both by Blackman and Vigna.
/// </summary>
/// <remarks>
/// Draw each concern from a stream of its own (<see cref="Stream"/>). One more draw for prices then doesn't change the
/// faults of a run. Durations and amounts are rounded, because <see cref="Math.Log(double)"/> may differ in the last digit
/// between platforms.
/// </remarks>
public sealed class SimulationRandom
{
    private readonly ulong _seed;
    private readonly Dictionary<string, SimulationRandom> _streams = new(StringComparer.Ordinal);
    private ulong _a;
    private ulong _b;
    private ulong _c;
    private ulong _d;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulationRandom"/> class.
    /// </summary>
    /// <param name="seed">The seed.</param>
    public SimulationRandom(SimulationSeed seed)
        : this(seed.Value)
    {
    }

    internal SimulationRandom(ulong a, ulong b, ulong c, ulong d)
    {
        (_a, _b, _c, _d) = (a, b, c, d);
    }

    private SimulationRandom(ulong seed)
    {
        _seed = seed;
        var state = seed;
        _a = SplitMix(ref state);
        _b = SplitMix(ref state);
        _c = SplitMix(ref state);
        _d = SplitMix(ref state);
    }

    /// <summary>
    /// Gets the stream with a name. The same name gives the same stream, which goes on where it was.
    /// </summary>
    /// <param name="name">The name of what is drawn from it, such as <c>faults</c>.</param>
    /// <returns>The stream.</returns>
    public SimulationRandom Stream(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        if (!_streams.TryGetValue(name, out var stream))
        {
            _streams[name] = stream = new SimulationRandom(_seed ^ Hash(name));
        }

        return stream;
    }

    /// <summary>
    /// Draws 64 bits.
    /// </summary>
    public ulong NextUInt64()
    {
        var result = BitOperations.RotateLeft(_b * 5, 7) * 9;
        var shifted = _b << 17;
        _c ^= _a;
        _d ^= _b;
        _b ^= _c;
        _a ^= _d;
        _c ^= shifted;
        _d = BitOperations.RotateLeft(_d, 45);

        return result;
    }

    /// <summary>
    /// Draws a number of at least 0 and below 1.
    /// </summary>
    public double NextDouble()
        => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

    /// <summary>
    /// Draws a whole number.
    /// </summary>
    /// <param name="minimum">The lowest number.</param>
    /// <param name="maximum">The highest number, which can be drawn too.</param>
    public long Next(long minimum, long maximum)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximum, minimum);

        var count = (ulong)(maximum - minimum) + 1;

        if (count == 0)
        {
            return (long)NextUInt64();
        }

        // Numbers past the last whole multiple are drawn again, so that no number is more likely than another.
        var limit = ulong.MaxValue - ulong.MaxValue % count;
        ulong drawn;

        do
        {
            drawn = NextUInt64();
        }
        while (drawn >= limit);

        return minimum + (long)(drawn % count);
    }

    /// <summary>
    /// Draws a whole number.
    /// </summary>
    /// <param name="minimum">The lowest number.</param>
    /// <param name="maximum">The highest number, which can be drawn too.</param>
    public int Next(int minimum, int maximum)
        => (int)Next((long)minimum, maximum);

    /// <summary>
    /// Says whether something with a probability happens.
    /// </summary>
    /// <param name="probability">The probability, from 0 to 1.</param>
    public bool NextBool(double probability)
        => NextDouble() < probability;

    /// <summary>
    /// Draws one of some items.
    /// </summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="items">The items.</param>
    public T Pick<T>(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfZero(items.Count, nameof(items));

        return items[Next(0, items.Count - 1)];
    }

    /// <summary>
    /// Draws one of some items, some more often than others.
    /// </summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="items">The items with their weights. The weights don't have to add up to anything.</param>
    public T PickWeighted<T>(IReadOnlyList<(T Item, double Weight)> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var total = items.Sum(item => item.Weight);

        if (total <= 0)
        {
            throw new ArgumentException("At least one item needs a weight above zero.", nameof(items));
        }

        var drawn = NextDouble() * total;

        foreach (var (item, weight) in items)
        {
            drawn -= weight;

            if (drawn < 0)
            {
                return item;
            }
        }

        return items.Last(item => item.Weight > 0).Item;
    }

    /// <summary>
    /// Puts items in a random order.
    /// </summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="items">The items.</param>
    /// <returns>A new array.</returns>
    public T[] Shuffle<T>(IEnumerable<T> items)
    {
        T[] shuffled = [.. items];

        for (var index = shuffled.Length - 1; index > 0; index--)
        {
            var other = Next(0, index);
            (shuffled[index], shuffled[other]) = (shuffled[other], shuffled[index]);
        }

        return shuffled;
    }

    /// <summary>
    /// Draws a length of time, in whole milliseconds.
    /// </summary>
    /// <param name="minimum">The shortest.</param>
    /// <param name="maximum">The longest.</param>
    public TimeSpan NextDuration(TimeSpan minimum, TimeSpan maximum)
        => TimeSpan.FromMilliseconds(Next((long)minimum.TotalMilliseconds, (long)maximum.TotalMilliseconds));

    /// <summary>
    /// Draws the time until the next of events that happen independently, such as calls that come in.
    /// </summary>
    /// <param name="mean">The average time.</param>
    public TimeSpan NextExponential(TimeSpan mean)
        => TimeSpan.FromMilliseconds(Math.Round(-mean.TotalMilliseconds * Math.Log(1 - NextDouble())));

    /// <summary>
    /// Draws a length of time that is mostly near the median and sometimes much longer, such as a network delay or a talk.
    /// </summary>
    /// <param name="median">Half the lengths are shorter.</param>
    /// <param name="spread">How far lengths differ: 0 gives always the median, 1 gives one in six above 2.7 times it.</param>
    public TimeSpan NextLogNormal(TimeSpan median, double spread)
    {
        var normal = Math.Sqrt(-2 * Math.Log(1 - NextDouble())) * Math.Cos(2 * Math.PI * NextDouble());

        return TimeSpan.FromMilliseconds(Math.Round(median.TotalMilliseconds * Math.Exp(spread * normal)));
    }

    /// <summary>
    /// Draws an amount of money.
    /// </summary>
    /// <param name="minimum">The lowest amount.</param>
    /// <param name="maximum">The highest amount.</param>
    /// <param name="decimals">The digits after the point.</param>
    public decimal NextAmount(decimal minimum, decimal maximum, int decimals = 2)
    {
        var unit = 1m;

        for (var digit = 0; digit < decimals; digit++)
        {
            unit /= 10;
        }

        return Next((long)Math.Ceiling(minimum / unit), (long)Math.Floor(maximum / unit)) * unit;
    }

    /// <summary>
    /// Draws a quantity: mostly one, sometimes a few, rarely as many as possible.
    /// </summary>
    /// <param name="maximum">The highest quantity.</param>
    public int NextQuantity(int maximum)
        => NextDouble() switch
        {
            < 0.6 => 1,
            < 0.95 => Next(1, Math.Min(5, maximum)),
            _ => Next(1, maximum),
        };

    /// <summary>
    /// Draws a day.
    /// </summary>
    /// <param name="first">The first day.</param>
    /// <param name="last">The last day, which can be drawn too.</param>
    public DateOnly NextDate(DateOnly first, DateOnly last)
        => first.AddDays(Next(0, last.DayNumber - first.DayNumber));

    internal static ulong SplitMix(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        var value = state;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;

        return value ^ (value >> 31);
    }

    // FNV-1a. string.GetHashCode differs in every process.
    private static ulong Hash(string name)
    {
        var hash = 14695981039346656037UL;

        foreach (var value in Encoding.UTF8.GetBytes(name))
        {
            hash = (hash ^ value) * 1099511628211UL;
        }

        return hash;
    }
}
