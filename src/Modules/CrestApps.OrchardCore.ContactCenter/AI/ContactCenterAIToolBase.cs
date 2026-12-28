using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// The base of the Contact Center AI tools. A tool's registration says who may call it, and the access gate checks that
/// before the tool runs, so nothing here does. Each tool runs as its caller, shows only the queues and campaigns the caller
/// oversees, reads through the services the supervisor dashboard and the reports read, changes nothing on the site, and
/// keeps what it returns to a size a model can read.
/// </summary>
internal abstract class ContactCenterAIToolBase : AIFunction
{
    /// <summary>
    /// The most characters a tool returns. A larger answer is replaced by a request to narrow the question, so one call can
    /// never flood the model's context or return a whole tenant's records.
    /// </summary>
    internal const int MaxResultCharacters = 24_000;

    /// <summary>
    /// The most rows of one list a tool returns. Every list says how many there were in all.
    /// </summary>
    internal const int MaxListItems = 40;

    /// <summary>
    /// The options the tools write their results with.
    /// </summary>
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        // The caller decides which queues and campaigns are shown, not whether the tool runs. An API key or a role that AI
        // work runs as is a caller too: it has no agent entitlement record, so it oversees nothing.
        var user = AIToolCallerPrincipal.GetSignedIn(services);
        var result = await InvokeAsync(arguments, services, user, cancellationToken);
        var json = result as string ?? JsonSerializer.Serialize(result, JsonOptions);

        return json.Length <= MaxResultCharacters
            ? json
            : Error($"The answer was larger than the {MaxResultCharacters} characters a tool may return. Ask again with a narrower filter, such as one queue, one campaign, one agent or a shorter time range.");
    }

    /// <summary>
    /// Runs the tool.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the request.</param>
    /// <param name="user">The caller, a person or a service, or <see langword="null"/> when nobody is authenticated.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The result to give the model: JSON text, or an object written as JSON.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Writes an error the model can relay and must not work around.
    /// </summary>
    /// <param name="message">What went wrong and what to do about it.</param>
    /// <returns>The error as JSON text.</returns>
    protected static string Error(string message)
        => JsonSerializer.Serialize(new { error = message }, JsonOptions);

    /// <summary>
    /// Reads a text argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The trimmed text, or <see langword="null"/> when it is not given.</returns>
    internal static string Read(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var text = value is JsonElement element
            ? element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString()
            : value.ToString();

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// Reads a whole number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The number, or <see langword="null"/> when it is not given or not a number.</returns>
    protected static int? ReadInt(AIFunctionArguments arguments, string name)
        => int.TryParse(Read(arguments, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Reads a UTC date and time argument, as an ISO 8601 text.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The UTC time, or <see langword="null"/> when it is not given or cannot be read.</returns>
    protected static DateTime? ReadUtc(AIFunctionArguments arguments, string name)
        => DateTime.TryParse(
            Read(arguments, name),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out var value)
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : null;

    /// <summary>
    /// Makes a JSON schema from text.
    /// </summary>
    /// <param name="schema">The schema.</param>
    /// <returns>The schema.</returns>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);

    /// <summary>
    /// Writes a UTC time the way the tools do, to the second.
    /// </summary>
    /// <param name="value">The time. One with no kind is taken as UTC, since that is what is stored.</param>
    /// <returns>The time as ISO 8601 text in UTC, or <see langword="null"/>.</returns>
    internal static string Utc(DateTime? value)
    {
        if (value is not { } time)
        {
            return null;
        }

        // A time read from an index row has no kind, and ToUniversalTime would move it by the server's offset as if it
        // were local. Only a time that says it is local is converted.
        var utc = time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : time;

        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Keeps the first rows of a list and says how many there were.
    /// </summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="rows">The rows.</param>
    /// <param name="limit">The most rows to keep.</param>
    /// <returns>The list, with its total and whether it was cut.</returns>
    internal static ToolList<T> Limit<T>(IEnumerable<T> rows, int limit = MaxListItems)
    {
        var all = rows as IReadOnlyList<T> ?? rows.ToList();

        return new ToolList<T>(all.Count, all.Count > limit, all.Take(limit).ToList());
    }
}

/// <summary>
/// A list a tool returns: the rows kept, how many there were in all and whether some were left out.
/// </summary>
/// <typeparam name="T">The row type.</typeparam>
/// <param name="Total">How many rows there were before the list was cut.</param>
/// <param name="Truncated">Whether rows were left out.</param>
/// <param name="Items">The rows kept.</param>
internal sealed record ToolList<T>(int Total, bool Truncated, IReadOnlyList<T> Items);
