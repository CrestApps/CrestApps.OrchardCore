using System.Globalization;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What was typed after a command: words, and options such as <c>--calls 200</c>.
/// </summary>
internal sealed class CommandOptions
{
    private readonly Dictionary<string, string> _options = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _words = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandOptions"/> class.
    /// </summary>
    /// <param name="arguments">What was typed.</param>
    public CommandOptions(IReadOnlyList<string> arguments)
    {
        for (var index = 0; index < arguments.Count; index++)
        {
            if (!arguments[index].StartsWith("--", StringComparison.Ordinal))
            {
                _words.Add(arguments[index]);

                continue;
            }

            if (index + 1 == arguments.Count)
            {
                throw new ArgumentException($"The option '{arguments[index]}' has no value.");
            }

            _options[arguments[index][2..]] = arguments[++index];
        }
    }

    /// <summary>
    /// Gets the words that are no options.
    /// </summary>
    public IReadOnlyList<string> Words => _words;

    /// <summary>
    /// Gets an option.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="otherwise">What to use when it wasn't given.</param>
    /// <returns>The value.</returns>
    public string GetText(string name, string otherwise = null)
        => _options.GetValueOrDefault(name, otherwise);

    /// <summary>
    /// Gets an option that is a number.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="otherwise">What to use when it wasn't given.</param>
    /// <returns>The value.</returns>
    public int GetNumber(string name, int otherwise)
        => _options.TryGetValue(name, out var text)
            ? int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture)
            : otherwise;

    /// <summary>
    /// Gets the seed all others come from. A new one every time when none was given.
    /// </summary>
    /// <returns>The seed.</returns>
    public SimulationSeed GetSeed()
        => GetText("seed") is { Length: > 0 } text
            ? SimulationSeed.Parse(text)
            : SimulationSeed.Parse($"v1:{(ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds():x16}");
}
