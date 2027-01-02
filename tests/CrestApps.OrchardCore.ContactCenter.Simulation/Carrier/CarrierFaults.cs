using System.Globalization;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What can go wrong between the carrier and the application. Commands are the boundary <see cref="Command"/>, messages
/// from the carrier the boundary <see cref="Webhook"/>, and the far end the boundary <see cref="Line"/>.
/// </summary>
public static class CarrierFaults
{
    /// <summary>The boundary of the requests the application makes.</summary>
    public const string Command = "command";

    /// <summary>The boundary of the messages the carrier sends.</summary>
    public const string Webhook = "webhook";

    /// <summary>The boundary of the moment a message about a new call comes, against the answer to its request.</summary>
    public const string Timing = "timing";

    /// <summary>The boundary of the far end.</summary>
    public const string Line = "line";

    /// <summary>The request is refused and has no effect.</summary>
    public const string Refused = "refused";

    /// <summary>The request fails and has no effect, and the application cannot know that.</summary>
    public const string Error = "error";

    /// <summary>The request took effect, and its answer never came.</summary>
    public const string NoAnswer = "no-answer";

    /// <summary>The message never comes.</summary>
    public const string Lost = "lost";

    /// <summary>The message comes twice.</summary>
    public const string Twice = "twice";

    /// <summary>The message comes late, and may be overtaken.</summary>
    public const string Late = "late";

    /// <summary>The message comes before the request that caused it is answered.</summary>
    public const string Early = "early";

    /// <summary>The verdict on who answered is wrong.</summary>
    public const string WrongVerdict = "wrong-verdict";

    /// <summary>The far end hangs up as soon as it was answered.</summary>
    public const string HangsUpAtOnce = "hangs-up-at-once";

    /// <summary>The far end rings on for a while after it was canceled.</summary>
    public const string RingsOn = "rings-on";

    /// <summary>The argument that holds how long, in milliseconds.</summary>
    public const string Milliseconds = "ms";

    /// <summary>
    /// Gets every fault with its meaning.
    /// </summary>
    public static FaultKinds Kinds { get; } = new FaultKinds()
        .Add(Refused, "The carrier refuses the request; nothing happened.")
        .Add(Error, "The request failed on the way; nothing happened, and the application cannot know.")
        .Add(NoAnswer, "The request took effect, and its answer never came.")
        .Add(Lost, "The message never comes.")
        .Add(Twice, "The message comes twice.")
        .Add(Late, "The message comes late, and may be overtaken by later ones.")
        .Add(Early, "The message comes before the request that caused it is answered.")
        .Add(WrongVerdict, "The verdict on who answered is wrong.")
        .Add(HangsUpAtOnce, "The far end hangs up as soon as it answered.")
        .Add(RingsOn, "The far end rings on for a while after it was canceled.");

    /// <summary>
    /// Gets how often each fault happens in an ordinary run.
    /// </summary>
    public static IReadOnlyList<FaultRate> Usual { get; } =
    [
        new(Command, "*", 0.005, Refused),
        new(Command, "*", 0.005, Error),
        new(Command, "*", 0.005, NoAnswer),
        new(Webhook, "*", 0.01, Lost),
        new(Webhook, "*", 0.02, Twice),
        new(Webhook, "*", 0.03, random => After(Late, random.Next(500, 20_000))),
        new(Timing, "initiated", 0.05, Early),
        new(Line, "verdict", 0.03, WrongVerdict),
        new(Line, "answer", 0.02, HangsUpAtOnce),
        new(Line, "cancel", 0.05, random => After(RingsOn, random.Next(500, 5_000))),
    ];

    /// <summary>
    /// Creates a fault that lasts.
    /// </summary>
    /// <param name="kind">The fault.</param>
    /// <param name="milliseconds">How long.</param>
    /// <returns>The fault.</returns>
    public static Fault After(string kind, int milliseconds)
        => new(kind, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Milliseconds] = milliseconds.ToString(CultureInfo.InvariantCulture),
        });

    /// <summary>
    /// Reads how long a fault lasts.
    /// </summary>
    /// <param name="fault">The fault.</param>
    /// <returns>How long.</returns>
    public static TimeSpan GetDuration(Fault fault)
    {
        ArgumentNullException.ThrowIfNull(fault);

        return fault.Arguments.TryGetValue(Milliseconds, out var text) && int.TryParse(text, CultureInfo.InvariantCulture, out var milliseconds)
            ? TimeSpan.FromMilliseconds(milliseconds)
            : TimeSpan.Zero;
    }
}
