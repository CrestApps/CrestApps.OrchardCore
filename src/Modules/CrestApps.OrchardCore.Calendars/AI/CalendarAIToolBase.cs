using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Calendars.AI;

/// <summary>
/// A calendar AI tool. It works on the calendars of the person signed in to the chat: their personal calendar and the
/// calendars shared with them. Its registration says who may call it.
/// </summary>
public abstract class CalendarAIToolBase : AIFunction
{
    /// <summary>
    /// The options the tools write their results with.
    /// </summary>
    protected static readonly JsonSerializerOptions JsonOptions = JsonSerializerOptions.Web;

    /// <summary>
    /// The answer when nobody is signed in to the chat.
    /// </summary>
    public const string NoSignedInUserMessage = "Nothing was done: the calendar tools work on the signed-in user's own calendars and the calendars shared with them, and nobody is signed in to this chat.";

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        // The caller the chat hubs and channels publish through IUserAccessor, or the request's user.
        var user = arguments.Services is null ? null : AIToolCallerPrincipal.GetSignedIn(arguments.Services);

        // Calendars belong to people and are shared with people, so the tools need someone signed in to work on.
        if (user is null)
        {
            return NoSignedInUserMessage;
        }

        return await InvokeAsync(arguments, arguments.Services, user, cancellationToken);
    }

    /// <summary>
    /// Runs the tool for a signed-in person.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The request's services.</param>
    /// <param name="user">The person using the AI.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Reads a string argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    protected static string Read(AIFunctionArguments arguments, string name)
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
    /// Reads a list argument, given as an array or a comma separated string.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The items.</returns>
    protected static IList<string> ReadList(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return [];
        }

        if (value is JsonElement { ValueKind: JsonValueKind.Array } array)
        {
            return array.EnumerateArray().Select(item => item.ToString()).Where(item => !string.IsNullOrWhiteSpace(item)).ToList();
        }

        return Workflows.CalendarWorkflowService.Split(Read(arguments, name));
    }

    /// <summary>
    /// Reads a text argument as <see cref="Read"/> does, for what describes a call.
    /// </summary>
    /// <param name="arguments">The arguments of the tool call.</param>
    /// <param name="name">The name of the argument.</param>
    /// <returns>The trimmed text, or <see langword="null"/> when it is missing or empty.</returns>
    internal static string ReadText(AIFunctionArguments arguments, string name)
        => Read(arguments, name);

    /// <summary>
    /// Reads a list argument as <see cref="ReadList"/> does, for what describes a call.
    /// </summary>
    /// <param name="arguments">The arguments of the tool call.</param>
    /// <param name="name">The name of the argument.</param>
    /// <returns>The texts given.</returns>
    internal static IList<string> ReadTexts(AIFunctionArguments arguments, string name)
        => ReadList(arguments, name);

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    /// <param name="schema">The schema text.</param>
    /// <returns>The schema.</returns>
    protected static JsonElement Schema(string schema)
    {
        return JsonSerializer.Deserialize<JsonElement>(schema);
    }
}
