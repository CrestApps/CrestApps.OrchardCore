using System.Collections.Concurrent;
using CrestApps.OrchardCore.OutboundRules.Reference;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Asks the gate and the reference about the same random contacts.
/// </summary>
/// <param name="Count">How many contacts.</param>
/// <param name="AllowedCount">How many both allow.</param>
/// <param name="StricterCount">How many only the company's own settings stop.</param>
/// <param name="Differences">Those about which the two don't agree, in order.</param>
internal sealed record RuleComparison(int Count, int AllowedCount, int StricterCount, IReadOnlyList<RuleDifference> Differences, int RepeatedCount, IReadOnlyList<int> Unrepeatable)
{
    private const int RepeatsEvery = 10;

    /// <summary>
    /// Compares the two.
    /// </summary>
    /// <param name="gate">The gate.</param>
    /// <param name="seed">What the contacts are made from.</param>
    /// <param name="count">How many.</param>
    /// <param name="untilFirst">Whether the first difference is enough.</param>
    /// <returns>What came out.</returns>
    public static RuleComparison Run(GateReader gate, SimulationSeed seed, int count, bool untilFirst = false)
    {
        var differences = new ConcurrentBag<RuleDifference>();
        var unrepeatable = new ConcurrentBag<int>();
        var repeated = 0;
        var allowed = 0;
        var stricter = 0;

        Parallel.For(0, count, (index, loop) =>
        {
            var random = new SimulationRandom(seed.Derive(index));
            var contact = PlannedContactGenerator.Create(random.Stream("contact"));
            var settings = OwnSettings.Create(random.Stream("settings"));

            var decision = gate.Read(contact, settings);
            var answer = LawReader.Read(contact);

            // Storing a decision and reading it back is most of the work, so a part of them is made again.
            if (index % RepeatsEvery == 0)
            {
                Interlocked.Increment(ref repeated);

                if (!gate.IsRepeatable(contact, settings))
                {
                    unrepeatable.Add(index);
                }
            }

            if (decision.IsAllowed == answer.IsLawful)
            {
                if (answer.IsLawful)
                {
                    Interlocked.Increment(ref allowed);
                }

                return;
            }

            // A company may ask for more than the law. Then the gate has to allow it once the company doesn't.
            if (answer.IsLawful && settings != OwnSettings.None && gate.Read(contact, OwnSettings.None).IsAllowed)
            {
                Interlocked.Increment(ref stricter);

                return;
            }

            differences.Add(new RuleDifference(index, contact, settings, decision, answer));

            if (untilFirst)
            {
                loop.Stop();
            }
        });

        return new RuleComparison(count, allowed, stricter, [.. differences.OrderBy(difference => difference.Index)], repeated, [.. unrepeatable.Order()]);
    }
}
