using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// The AI tool of a suggestion kind: it asks the kind for a suggestion about a record for the signed-in user, and answers
/// with the draft and the page where the user accepts or rejects it. As every AI tool, it checks no permission: whoever
/// may use the AI profile or agent may use it, on any record (<see cref="AISuggestionContext.CheckAccess"/> is off). The
/// user must be signed in, as the suggestion is theirs. The tool never applies anything.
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

        if (arguments.Services.GetService<IHttpContextAccessor>()?.HttpContext?.User is not { Identity.IsAuthenticated: true } user)
        {
            return "Only a signed-in user can ask for suggestions.";
        }

        var context = new AISuggestionContext
        {
            SubjectId = Text(arguments, "id"),
            User = user,
            CheckAccess = false,
        };

        foreach (var name in arguments.Keys.Where(name => !string.Equals(name, "id", StringComparison.OrdinalIgnoreCase)))
        {
            if (Text(arguments, name) is { } value)
            {
                context.Values[name] = value;
            }
        }

        if (string.IsNullOrEmpty(context.SubjectId))
        {
            return "Say which record: its id.";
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
