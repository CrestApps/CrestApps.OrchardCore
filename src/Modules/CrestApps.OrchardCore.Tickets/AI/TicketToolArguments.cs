using System.Globalization;
using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.Calendars;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Reads the arguments of the ticket tools the same way in a tool and in the policy that decides who may call it, so the
/// permission checked is for what the call does.
/// </summary>
internal static class TicketToolArguments
{
    private static readonly string[] _localTimeFormats = ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"];

    /// <summary>
    /// Reads a text argument.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The trimmed text, or <see langword="null"/> when it is missing or blank.</returns>
    public static string Text(AIFunctionArguments arguments, string name)
        => arguments.TryGetFirstString(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    /// <summary>
    /// Reads an argument that takes a list of words. A model gives one as a list or as a comma separated text.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The words, none when the argument is missing or blank.</returns>
    public static string[] Words(AIFunctionArguments arguments, string name)
    {
        var text = arguments.TryGetValue(name, out var value) && value is JsonElement { ValueKind: JsonValueKind.Array } list
            ? list.GetRawText()
            : Text(arguments, name);

        return (text ?? string.Empty).Split([',', '[', ']', '"', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>
    /// Whether the call gives any of the arguments a value. A blank text is none: models also send one for an argument
    /// they don't use.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="names">The arguments' names.</param>
    /// <returns><see langword="true"/> when one of them is given.</returns>
    public static bool HasAny(AIFunctionArguments arguments, IEnumerable<string> names)
        => names.Any(name => arguments.TryGetValue(name, out var value) && value is not null && !string.IsNullOrWhiteSpace(value.ToString()));

    /// <summary>
    /// Reads a date and time in the user's or the site's time zone, as the ticket pages take one.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>
    /// Whether the value can be read, and the time in UTC, or <see langword="null"/> when the argument is missing or blank.
    /// </returns>
    public static async Task<(bool IsValid, DateTime? Utc)> ReadLocalTimeAsync(AIFunctionArguments arguments, string name)
    {
        if (Text(arguments, name) is not { } text)
        {
            return (true, null);
        }

        // The tools give times with their offset, and a model may hand one back.
        if (DateTimeOffset.TryParseExact(text, "yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var withOffset))
        {
            return (true, withOffset.UtcDateTime);
        }

        return DateTime.TryParseExact(text, _localTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? (true, await arguments.Services.GetRequiredService<ILocalClock>().ToUtcLenientAsync(local))
            : (false, null);
    }
}
