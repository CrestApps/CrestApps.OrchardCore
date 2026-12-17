using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.AI.Tools;

/// <summary>
/// A Learning AI tool. Whoever may use the AI profile that includes it may run it; a tool that works on the signed-in
/// learner's own learning says so when nobody is signed in.
/// </summary>
public abstract class LearningAIToolBase : AIFunction
{
    /// <summary>
    /// The answer of a tool that works on the signed-in learner's own learning when nobody is signed in.
    /// </summary>
    public const string NoSignedInLearnerMessage = "Nothing was done: this works on the signed-in learner's own learning, and nobody is signed in to this chat.";

    /// <summary>
    /// The options the tools write their results with.
    /// </summary>
    protected static readonly JsonSerializerOptions JsonOptions = JsonSerializerOptions.Web;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <summary>
    /// Gets a value indicating whether the tool works on the signed-in learner's own learning, so it needs someone
    /// signed in.
    /// </summary>
    protected virtual bool WorksOnSignedInLearner => false;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var services = arguments.Services;
        var user = services?.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(user.FindFirstValue(ClaimTypes.NameIdentifier)))
        {
            if (WorksOnSignedInLearner)
            {
                return NoSignedInLearnerMessage;
            }

            user = null;
        }

        return await InvokeAsync(arguments, services, user, cancellationToken);
    }

    /// <summary>
    /// Runs the tool.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The request's services.</param>
    /// <param name="user">The signed-in person using the AI, or <see langword="null"/> when nobody is signed in (never
    /// <see langword="null"/> for a tool that <see cref="WorksOnSignedInLearner"/>).</param>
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
            : Convert.ToString(value, CultureInfo.InvariantCulture);

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// Reads a whole number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    protected static int? ReadInt(AIFunctionArguments arguments, string name)
        => int.TryParse(Read(arguments, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    /// <param name="schema">The schema text.</param>
    /// <returns>The schema.</returns>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);

    /// <summary>
    /// Writes a result as JSON.
    /// </summary>
    /// <param name="value">The result.</param>
    /// <returns>The JSON.</returns>
    protected static string Json(object value)
        => JsonSerializer.Serialize(value, JsonOptions);
}
