using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// The base of an AI tool that works for the signed-in user: it refuses an argument the tool doesn't declare, and a call
/// nobody is signed in for, and words every refusal the same way. Whether the user may use the tool is decided by the
/// tool's access rule.
/// </summary>
public abstract class SignedInAITool : AIFunction
{
    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <summary>
    /// Gets how a refusal starts, such as <c>Nobody was enrolled</c>.
    /// </summary>
    protected abstract string Refused { get; }

    /// <inheritdoc/>
    protected sealed override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (AIModuleTools.FindUnknownArgument(arguments, JsonSchema) is { } unknown)
        {
            return Refuse($"'{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.");
        }

        var services = arguments.Services;
        var caller = AIToolCallerPrincipal.GetSignedIn(services);

        return caller is null
            ? Refuse("nobody is signed in to this chat.")
            : await InvokeAsync(arguments, services, caller, cancellationToken);
    }

    /// <summary>
    /// Does the work of the tool.
    /// </summary>
    /// <param name="arguments">The arguments; every one of them is declared.</param>
    /// <param name="services">The services of the call.</param>
    /// <param name="caller">The signed-in user.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The answer.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken);

    /// <summary>
    /// Words a refusal.
    /// </summary>
    /// <param name="reason">Why, as the end of a sentence.</param>
    /// <returns>The refusal.</returns>
    protected string Refuse(string reason)
        => $"{Refused}: {reason}";

    /// <summary>
    /// Reads a JSON schema.
    /// </summary>
    /// <param name="schema">The schema.</param>
    /// <returns>The schema as an element.</returns>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);

    /// <summary>
    /// Gets the id of a user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The id, or <see langword="null"/>.</returns>
    protected static string UserIdOf(ClaimsPrincipal user)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier);
}
