using System.Globalization;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// The number a whole run follows from. It is written with the version of the kit, such as <c>v1:00000000000004d2</c>.
/// </summary>
/// <param name="Value">The number.</param>
public readonly record struct SimulationSeed(ulong Value)
{
    /// <summary>
    /// Reads a seed that was printed before.
    /// </summary>
    /// <param name="text">The printed seed.</param>
    /// <returns>The seed.</returns>
    /// <exception cref="FormatException">Thrown when the text isn't a seed, or is one of another version of the kit.</exception>
    public static SimulationSeed Parse(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);

        var parts = text.Split(':');

        if (parts.Length != 2 || !parts[0].StartsWith('v') ||
            !int.TryParse(parts[0].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var version) ||
            !ulong.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            throw new FormatException($"'{text}' isn't a seed. A seed looks like {new SimulationSeed(1234)}.");
        }

        if (version != SimulationKit.Version)
        {
            throw new FormatException($"The seed '{text}' belongs to version {version} of the simulation kit, and this is version {SimulationKit.Version}. It would give another run.");
        }

        return new SimulationSeed(value);
    }

    /// <summary>
    /// Gets the seed of a part of the run, such as one of many worlds.
    /// </summary>
    /// <param name="index">The position of the part.</param>
    /// <returns>The seed of the part.</returns>
    public SimulationSeed Derive(int index)
    {
        var state = Value ^ (0x9E3779B97F4A7C15UL * ((ulong)(uint)index + 1));

        return new SimulationSeed(SimulationRandom.SplitMix(ref state));
    }

    /// <inheritdoc/>
    public override string ToString()
        => string.Create(CultureInfo.InvariantCulture, $"v{SimulationKit.Version}:{Value:x16}");
}
