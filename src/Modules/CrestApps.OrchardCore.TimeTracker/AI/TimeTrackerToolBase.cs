using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.TimeTracker.AI;

/// <summary>
/// A Time Tracker AI tool. It does not check permissions: whoever may use the AI profile that includes the tool may run
/// it. It acts as the signed-in person when there is one.
/// </summary>
internal abstract class TimeTrackerToolBase : AIFunction
{
    /// <summary>
    /// What a person's own clock tool says when nobody is signed in.
    /// </summary>
    public const string SelfSignInRequired = "Nothing was done: this works on the signed-in user's own time, and nobody is signed in to this chat.";

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        // The chat hubs publish the caller through IUserAccessor for the whole invocation; the request's user is the fallback.
        var published = arguments.Services?.GetService<IUserAccessor>()?.User;
        var user = published?.Identity?.IsAuthenticated == true
            ? published
            : arguments.Services?.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated != true)
        {
            user = null;
        }

        return await InvokeAsync(arguments, arguments.Services, user, cancellationToken);
    }

    /// <summary>
    /// Runs the tool.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The request's services.</param>
    /// <param name="user">The signed-in caller, or <see langword="null"/> when nobody is signed in.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    /// <param name="schema">The schema text.</param>
    /// <returns>The schema.</returns>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);
}
