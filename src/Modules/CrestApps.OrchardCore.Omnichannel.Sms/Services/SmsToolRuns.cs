using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Conversations;

namespace CrestApps.OrchardCore.Omnichannel.Sms.Services;

/// <summary>
/// Stored on a customer's prompt in an automated SMS conversation: the tools that ran while a reply to it was composed.
/// When that reply was never sent, the next attempt answers from these results instead of running the tools again, so a
/// callback is not booked twice.
/// </summary>
internal sealed class SmsToolRuns
{
    /// <summary>
    /// The longest text of one tool's arguments or result that is kept with the prompt.
    /// </summary>
    internal const int MaxTextLength = 4_000;

    /// <summary>
    /// Gets or sets the runs, oldest first.
    /// </summary>
    public List<AIToolRun> Runs { get; set; } = [];

    /// <summary>
    /// Adds runs to the ones a prompt already has.
    /// </summary>
    /// <param name="prompt">The customer's prompt the reply was composed for.</param>
    /// <param name="runs">The tools that ran.</param>
    public static void Add(AIChatSessionPrompt prompt, IEnumerable<AIToolRun> runs)
    {
        ArgumentNullException.ThrowIfNull(prompt);

        var recorded = prompt.GetOrCreate<SmsToolRuns>();

        recorded.Runs.AddRange(runs.Select(run => new AIToolRun
        {
            Name = run.Name,
            Arguments = Shorten(run.Arguments),
            Result = Shorten(run.Result),
        }));

        prompt.Put(recorded);
    }

    /// <summary>
    /// Gets what each tool that already ran for a prompt returns when the model calls it again.
    /// </summary>
    /// <param name="prompt">The customer's prompt a reply is composed for.</param>
    /// <returns>The results by tool name; empty when no tool ran for it.</returns>
    public static Dictionary<string, string> GetResults(AIChatSessionPrompt prompt)
    {
        if (prompt is null || !prompt.TryGet<SmsToolRuns>(out var recorded))
        {
            return [];
        }

        return recorded.Runs
            .GroupBy(run => run.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                runs => runs.Key,
                runs => "This tool already ran for the customer's latest message, so it was not run again. Answer the customer from what it returned:"
                    + string.Concat(runs.Select(run => $"\nCalled with {run.Arguments}, it returned: {run.Result}")),
                StringComparer.OrdinalIgnoreCase);
    }

    private static string Shorten(string text)
        => text?.Length > MaxTextLength
            ? string.Concat(text.AsSpan(0, MaxTextLength), "...")
            : text;
}
