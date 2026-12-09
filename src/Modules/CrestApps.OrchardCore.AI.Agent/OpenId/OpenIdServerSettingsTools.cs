using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using OrchardCore.OpenId;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.OpenId;

/// <summary>
/// Reads and writes the OpenID server or validation settings through Orchard Core's own deployment and recipe steps
/// (<c>OpenIdServerDeploymentStep</c>/<c>OpenIdServerSettings</c> and <c>OpenIdValidationDeploymentStep</c>/
/// <c>OpenIdValidationSettings</c>), the way <c>saveAdminMenu</c> works: the services that store them live in the
/// OpenID module, which this module doesn't reference (issue 1412, O10).
/// </summary>
internal static class OpenIdServerSettingsSupport
{
    public const string Server = "server";

    public const string Validation = "validation";

    // The fields of each recipe step, with the kind of value each takes.
    private static readonly Dictionary<string, JsonValueKind> _serverFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AccessTokenFormat"] = JsonValueKind.String,
        ["Authority"] = JsonValueKind.String,
        ["DisableAccessTokenEncryption"] = JsonValueKind.True,
        ["EncryptionCertificateStoreLocation"] = JsonValueKind.String,
        ["EncryptionCertificateStoreName"] = JsonValueKind.String,
        ["EncryptionCertificateThumbprint"] = JsonValueKind.String,
        ["SigningCertificateStoreLocation"] = JsonValueKind.String,
        ["SigningCertificateStoreName"] = JsonValueKind.String,
        ["SigningCertificateThumbprint"] = JsonValueKind.String,
        ["EnableTokenEndpoint"] = JsonValueKind.True,
        ["EnableAuthorizationEndpoint"] = JsonValueKind.True,
        ["EnableLogoutEndpoint"] = JsonValueKind.True,
        ["EnableUserInfoEndpoint"] = JsonValueKind.True,
        ["EnableIntrospectionEndpoint"] = JsonValueKind.True,
        ["EnablePushedAuthorizationEndpoint"] = JsonValueKind.True,
        ["EnableRevocationEndpoint"] = JsonValueKind.True,
        ["AllowPasswordFlow"] = JsonValueKind.True,
        ["AllowClientCredentialsFlow"] = JsonValueKind.True,
        ["AllowAuthorizationCodeFlow"] = JsonValueKind.True,
        ["AllowRefreshTokenFlow"] = JsonValueKind.True,
        ["AllowHybridFlow"] = JsonValueKind.True,
        ["AllowImplicitFlow"] = JsonValueKind.True,
        ["DisableRollingRefreshTokens"] = JsonValueKind.True,
        ["RequireProofKeyForCodeExchange"] = JsonValueKind.True,
        ["RequirePushedAuthorizationRequests"] = JsonValueKind.True,
        ["RequireEndSessionConfirmation"] = JsonValueKind.True,
        ["UseReferenceAccessTokens"] = JsonValueKind.True,
    };

    private static readonly Dictionary<string, JsonValueKind> _validationFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tenant"] = JsonValueKind.String,
        ["MetadataAddress"] = JsonValueKind.String,
        ["Authority"] = JsonValueKind.String,
        ["Audience"] = JsonValueKind.String,
        ["DisableTokenTypeValidation"] = JsonValueKind.True,
    };

    private static readonly string[] _uriFields = ["Authority", "MetadataAddress"];

    public static bool TryGetKind(string kind, out string normalized)
    {
        normalized = kind?.Trim().ToLowerInvariant() switch
        {
            null or "" or Server => Server,
            Validation => Validation,
            _ => null,
        };

        return normalized is not null;
    }

    public static Permission GetPermission(string kind)
        => kind == Server ? OpenIdPermissions.ManageServerSettings : OpenIdPermissions.ManageValidationSettings;

    public static string GetStepName(string kind)
        => kind == Server ? "OpenIdServerSettings" : "OpenIdValidationSettings";

    public static IReadOnlyDictionary<string, JsonValueKind> GetFields(string kind)
        => kind == Server ? _serverFields : _validationFields;

    /// <summary>
    /// Reads the current settings through the deployment step that exports them.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="kind">server or validation.</param>
    /// <returns>The settings, keyed by the recipe step's field names, or <see langword="null"/> when the feature (or
    /// Deployment) is off.</returns>
    public static async Task<JsonObject> ReadAsync(IServiceProvider services, string kind)
    {
        var stepName = GetStepName(kind);
        var steps = await DeploymentPlanRunner.RunStepAsync(services, kind == Server ? "OpenIdServerDeploymentStep" : "OpenIdValidationDeploymentStep");
        var step = steps?.FirstOrDefault(candidate => string.Equals(candidate["name"]?.GetValue<string>(), stepName, StringComparison.OrdinalIgnoreCase));

        if (step is null)
        {
            return null;
        }

        var source = step[stepName] as JsonObject ?? step;
        var fields = GetFields(kind);
        var settings = new JsonObject();

        foreach (var field in fields.Keys)
        {
            var value = source.FirstOrDefault(member => string.Equals(member.Key, field, StringComparison.OrdinalIgnoreCase)).Value;

            settings[field] = value?.DeepClone();
        }

        return settings;
    }

    /// <summary>
    /// Checks changes against the fields of the step and merges them over the current settings.
    /// </summary>
    /// <param name="kind">server or validation.</param>
    /// <param name="current">The current settings.</param>
    /// <param name="changes">The changes.</param>
    /// <param name="problems">The problems found.</param>
    /// <returns>The merged settings.</returns>
    public static JsonObject Merge(string kind, JsonObject current, JsonObject changes, List<string> problems)
    {
        var fields = GetFields(kind);
        var merged = (JsonObject)current.DeepClone();

        foreach (var change in changes)
        {
            var field = fields.Keys.FirstOrDefault(name => string.Equals(name, change.Key, StringComparison.OrdinalIgnoreCase));

            if (field is null)
            {
                problems.Add($"'{change.Key}' is not a {kind} setting; the settings are {string.Join(", ", fields.Keys)}.");

                continue;
            }

            var value = change.Value;
            var expected = fields[field];

            if (expected == JsonValueKind.True)
            {
                if (value is not JsonValue boolean || !boolean.TryGetValue<bool>(out _))
                {
                    problems.Add($"{field} must be true or false.");

                    continue;
                }
            }
            else if (value is not null && (value is not JsonValue text || (text.GetValueKind() != JsonValueKind.String && text.GetValueKind() != JsonValueKind.Number)))
            {
                // The token format and certificate store fields are enums, exported as text or as a number.
                problems.Add($"{field} must be a text.");

                continue;
            }

            if (_uriFields.Contains(field) && value is JsonValue uri && uri.TryGetValue<string>(out var address) &&
                !string.IsNullOrWhiteSpace(address) && !Uri.TryCreate(address, UriKind.Absolute, out _))
            {
                problems.Add($"{field} must be an absolute address, such as https://login.example.com/.");

                continue;
            }

            merged[field] = value?.DeepClone();
        }

        return merged;
    }
}

/// <summary>
/// Reads the OpenID server settings (endpoints, flows, token formats, signing certificates and authority) or the
/// OpenID validation settings (authority, audience, metadata address or tenant), through Orchard Core's deployment step.
/// </summary>
public sealed class GetOpenIdServerSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getOpenIdServerSettings";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "kind": { "type": "string", "enum": ["server", "validation"], "description": "server (this site issues tokens) or validation (this site accepts tokens from a server). Defaults to server." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads the OpenID server settings (endpoints, flows, token formats, certificates, authority) or the validation settings (authority, audience, metadata address, tenant).";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        arguments.TryGetFirstString("kind", out var kindText);

        if (!OpenIdServerSettingsSupport.TryGetKind(kindText, out var kind))
        {
            return "Nothing was read: kind must be server or validation.";
        }

        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, OpenIdServerSettingsSupport.GetPermission(kind)))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var settings = await OpenIdServerSettingsSupport.ReadAsync(arguments.Services, kind);

        if (settings is null)
        {
            return $"Nothing was read: the OpenID {(kind == OpenIdServerSettingsSupport.Server ? "Server" : "Token Validation")} feature, or Deployment, is off on this site.";
        }

        return AgentToolResults.Json(new
        {
            kind,
            settings,
            note = "Change them with saveOpenIdServerSettings, sending only the settings to change.",
        });
    }
}

/// <summary>
/// Changes the OpenID server or validation settings through Orchard Core's recipe step, which saves them with the
/// OpenID module's own service. The changes are merged over the current settings, read through the deployment step.
/// </summary>
public sealed class SaveOpenIdServerSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveOpenIdServerSettings";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "kind": { "type": "string", "enum": ["server", "validation"], "description": "server or validation. Defaults to server." },
        "changes": { "type": "object", "description": "The settings to change, by the names getOpenIdServerSettings returns, such as {\"AllowPasswordFlow\":false}." }
      },
      "required": ["changes"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes the OpenID server or validation settings: send only the settings to change, by the names getOpenIdServerSettings returns. A wrong value can stop every app from signing in.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        arguments.TryGetFirstString("kind", out var kindText);

        if (!OpenIdServerSettingsSupport.TryGetKind(kindText, out var kind))
        {
            return "Nothing was saved: kind must be server or validation.";
        }

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OpenIdServerSettingsSupport.GetPermission(kind)))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!AgentToolArguments.TryReadJsonObject(arguments, "changes", out var changes) || changes is null || changes.Count == 0)
        {
            return "Nothing was saved: changes must be an object of the settings to change, as getOpenIdServerSettings returns them.";
        }

        var current = await OpenIdServerSettingsSupport.ReadAsync(services, kind);

        if (current is null)
        {
            return $"Nothing was saved: the OpenID {(kind == OpenIdServerSettingsSupport.Server ? "Server" : "Token Validation")} feature, or Deployment, is off on this site.";
        }

        var problems = new List<string>();
        var merged = OpenIdServerSettingsSupport.Merge(kind, current, changes, problems);

        if (problems.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", problems)}";
        }

        var step = (JsonObject)merged.DeepClone();
        step["name"] = OpenIdServerSettingsSupport.GetStepName(kind);

        IList<string> errors;

        try
        {
            errors = await RecipeStepRunner.RunAsync(services, OpenIdServerSettingsSupport.GetStepName(kind), step);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"Nothing was saved: the settings were not valid ({ex.Message}).";
        }

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        // The settings document is committed when the request ends, so the result describes what was sent.
        return AgentToolResults.Json(new
        {
            saved = true,
            kind,
            changed = changes.Select(change => change.Key).ToArray(),
            settings = merged,
            note = "The site applies the new OpenID settings after it reloads; check that the apps that sign in still work.",
        });
    }
}
