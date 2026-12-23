using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.AI.Agent.Workflows.Access;

/// <summary>
/// Finds the secrets that a workflow a tool writes uses. An activity such as 'Send Signed Webhook' names its secret in a
/// property that ends with <c>SecretName</c>, and signs what the caller wrote with it, for an address of the caller's
/// choice. The designer asks for the permission to view secrets before it lets a person choose one, so the tools do too.
/// </summary>
internal static class WorkflowSecretReferences
{
    private const string SecretNameSuffix = "SecretName";

    // As lenient as the tools are when they read the same text.
    private static readonly JsonDocumentOptions _documentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>
    /// Allows a call that names no secret, and one by a caller who may view secrets.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="context">The call.</param>
    /// <param name="definition">The workflow the call writes.</param>
    /// <returns>The decision.</returns>
    public static async ValueTask<AIToolAccessDecision> AuthorizeAsync(IAuthorizationService authorizationService, AIToolAccessContext context, JsonNode definition)
        => !AnyIn(definition) || await authorizationService.AuthorizeAsync(context.User, SecretPermissions.ViewSecrets)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Nothing was saved: this workflow names a secret (a setting that ends with SecretName), which takes the 'View secrets' permission. Leave the setting out, and let someone who has the permission choose the secret in the designer.");

    /// <summary>
    /// Reads JSON text, or returns <see langword="null"/> when it isn't JSON, which the tools refuse themselves.
    /// </summary>
    /// <param name="json">The text.</param>
    public static JsonNode Parse(string json)
    {
        try
        {
            return JsonNode.Parse(json, documentOptions: _documentOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Returns whether a secret is named anywhere in the JSON.
    /// </summary>
    /// <param name="node">The JSON.</param>
    public static bool AnyIn(JsonNode node)
        => node switch
        {
            JsonObject json => json.Any(property => IsReference(property.Key, property.Value) || AnyIn(property.Value)),
            JsonArray array => array.Any(AnyIn),
            _ => false,
        };

    private static bool IsReference(string name, JsonNode value)
        => name.EndsWith(SecretNameSuffix, StringComparison.OrdinalIgnoreCase) &&
            value is JsonValue &&
            !string.IsNullOrWhiteSpace(value.ToString());
}
