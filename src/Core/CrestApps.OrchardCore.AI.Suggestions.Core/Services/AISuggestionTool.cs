using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// The AI tool of a suggestion kind: it asks the kind for a suggestion about a record for the signed-in user, and answers
/// with the draft and the page where the user accepts or rejects it. Register it with
/// <see cref="AISuggestionToolPolicy{TKind}"/> as its access rule: a signed-in user who may ask about the record, as on
/// its page. The kind reads only what the caller may see. The tool never applies anything.
/// </summary>
/// <typeparam name="TKind">The suggestion kind.</typeparam>
public sealed class AISuggestionTool<TKind> : AIFunction
    where TKind : class, IAISuggestionKind
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private readonly TKind _kind;
    private readonly string _name;
    private readonly JsonElement _schema;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionTool{TKind}"/> class.
    /// </summary>
    /// <param name="kind">The suggestion kind.</param>
    public AISuggestionTool(TKind kind)
    {
        _kind = kind;
        _name = ToolName(kind.Name);

        var extra = string.IsNullOrWhiteSpace(kind.ToolParameters) ? string.Empty : "," + kind.ToolParameters;
        _schema = JsonSerializer.Deserialize<JsonElement>($$"""{"type":"object","properties":{"id":{"type":"string","description":"The id of the record."}{{extra}}},"required":["id"],"additionalProperties":false}""");
    }

    /// <summary>
    /// Gets the name of the tool of a kind.
    /// </summary>
    /// <param name="kindName">The kind's name.</param>
    /// <returns>The tool's name, such as <c>suggestTicketTriage</c>.</returns>
    public static string ToolName(string kindName)
        => "suggest" + kindName;

    /// <inheritdoc/>
    public override string Name => _name;

    /// <inheritdoc/>
    public override string Description => _kind.ToolDescription + " The answer is a draft for the user to check and accept on its page; nothing is applied, sent or published.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        // AISuggestionToolPolicy<TKind> allowed the call: a signed-in caller who may ask about this record. The kind
        // still reads only what they may see.
        var context = CreateContext(arguments, AIToolCallerPrincipal.GetSignedIn(arguments.Services));

        if (context.User is null || string.IsNullOrEmpty(context.SubjectId))
        {
            return "Say which record: its id.";
        }

        if (!arguments.Services.GetRequiredService<AISuggestionToolBudget>().TryTake(context.User))
        {
            return "Too many suggestions were asked for. Try again in a few minutes.";
        }

        var result = await _kind.SuggestAsync(context, cancellationToken);

        if (!result.Succeeded)
        {
            return result.Error;
        }

        var suggestion = result.Suggestion;

        return JsonSerializer.Serialize(new
        {
            suggestionId = suggestion.ItemId,
            status = suggestion.Status.ToString(),
            confidence = suggestion.Confidence,
            text = suggestion.Text,
            result = suggestion.Result,
            sources = suggestion.Sources.Select(source => source.ToString()),
            note = "This is a draft. Tell the user to open AI suggestions to accept or reject it.",
        }, _jsonOptions);
    }

    /// <summary>
    /// Makes the suggestion request of a call: the record's id, the caller, and the other arguments as extra values.
    /// </summary>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="user">The caller.</param>
    /// <returns>The request, which checks what the caller may see.</returns>
    internal static AISuggestionContext CreateContext(AIFunctionArguments arguments, ClaimsPrincipal user)
    {
        var context = new AISuggestionContext
        {
            SubjectId = arguments is null ? null : Text(arguments, "id"),
            User = user,
        };

        if (arguments is not null)
        {
            foreach (var name in arguments.Keys.Where(name => !string.Equals(name, "id", StringComparison.OrdinalIgnoreCase)))
            {
                if (Text(arguments, name) is { } value)
                {
                    context.Values[name] = value;
                }
            }
        }

        return context;
    }

    private static string Text(AIFunctionArguments arguments, string name)
        => arguments.TryGetFirstString(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}

/// <summary>
/// Helpers for kinds.
/// </summary>
public static class AISuggestionUsers
{
    /// <summary>
    /// Gets the id of a user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The id, or <see langword="null"/>.</returns>
    public static string IdOf(ClaimsPrincipal user)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier);
}
