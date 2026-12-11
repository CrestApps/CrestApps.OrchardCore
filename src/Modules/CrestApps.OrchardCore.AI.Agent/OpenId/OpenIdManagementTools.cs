using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OrchardCore.Environment.Shell;
using OrchardCore.OpenId;
using OrchardCore.OpenId.Abstractions.Descriptors;
using OrchardCore.OpenId.Abstractions.Managers;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.AI.Agent.OpenId;

/// <summary>
/// Creates or changes an OpenID client through Orchard Core's <c>OpenIdApplication</c> recipe step, which saves it the
/// way the Applications admin page does (<c>UpdateDescriptorFromSettings</c>). The client secret never passes through
/// chat: an existing client keeps its secret, and a new confidential client is refused, because its secret is typed
/// on the page.
/// </summary>
public sealed class SaveOpenIdApplicationTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveOpenIdApplication";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The id of the application to change, from listOpenIdApplications. Leave it out to create one." },
        "clientId": { "type": "string", "description": "The client id. Required for a new application; an existing one keeps its client id." },
        "displayName": { "type": "string", "description": "The name people see." },
        "type": { "type": "string", "enum": ["public", "confidential"], "description": "public (no secret, such as a browser or mobile app) or confidential. A new confidential client is created on the page, where its secret is typed." },
        "consentType": { "type": "string", "enum": ["explicit", "implicit", "external"], "description": "How users consent." },
        "redirectUris": { "type": "array", "items": { "type": "string" }, "description": "The absolute redirect URIs. Replaces the list." },
        "postLogoutRedirectUris": { "type": "array", "items": { "type": "string" }, "description": "The absolute post-logout redirect URIs. Replaces the list." },
        "flows": { "type": "array", "items": { "type": "string", "enum": ["authorizationCode", "clientCredentials", "hybrid", "implicit", "password", "refreshToken"] }, "description": "The flows the client may use. Replaces the list." },
        "endpoints": { "type": "array", "items": { "type": "string", "enum": ["logout", "introspection", "revocation"] }, "description": "The extra endpoints the client may call. Replaces the list." },
        "scopes": { "type": "array", "items": { "type": "string" }, "description": "The scopes the client may ask for, from listOpenIdScopes. Replaces the list." },
        "roles": { "type": "array", "items": { "type": "string" }, "description": "The roles a client using the client credentials flow gets. Replaces the list." },
        "requirePkce": { "type": "boolean", "description": "Whether the client must use PKCE." },
        "requirePushedAuthorizationRequests": { "type": "boolean", "description": "Whether the client must use pushed authorization requests." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes an OpenID client: type, flows, redirect URIs, scopes, roles, PKCE and consent. Lists replace the current ones; values left out are kept. The client secret is never set here: an existing client keeps it, and a new confidential client is created on the Applications page.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OpenIdPermissions.ManageApplications))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!AgentToolArguments.TryReadStrings(arguments, "redirectUris", out var redirectUris) ||
            !AgentToolArguments.TryReadStrings(arguments, "postLogoutRedirectUris", out var postLogoutRedirectUris) ||
            !AgentToolArguments.TryReadStrings(arguments, "flows", out var flows) ||
            !AgentToolArguments.TryReadStrings(arguments, "endpoints", out var endpoints) ||
            !AgentToolArguments.TryReadStrings(arguments, "scopes", out var scopes) ||
            !AgentToolArguments.TryReadStrings(arguments, "roles", out var roles))
        {
            return "Nothing was saved: redirectUris, postLogoutRedirectUris, flows, endpoints, scopes and roles must each be a list.";
        }

        arguments.TryGetFirstString("id", out var id);
        arguments.TryGetFirstString("clientId", out var clientId);
        arguments.TryGetFirstString("displayName", out var displayName);
        arguments.TryGetFirstString("type", out var type);
        arguments.TryGetFirstString("consentType", out var consentType);
        bool? requirePkce = arguments.TryGetFirst<bool>("requirePkce", out var pkce) ? pkce : null;
        bool? requirePar = arguments.TryGetFirst<bool>("requirePushedAuthorizationRequests", out var par) ? par : null;

        var manager = services.GetRequiredService<IOpenIdApplicationManager>();
        OpenIdApplicationState state;
        var isNew = string.IsNullOrWhiteSpace(id);

        if (isNew)
        {
            if (string.IsNullOrWhiteSpace(clientId))
            {
                return "Nothing was saved: a new application needs a clientId. To change one, give its id from listOpenIdApplications.";
            }

            if (await manager.FindByClientIdAsync(clientId.Trim(), cancellationToken) is not null)
            {
                return $"Nothing was saved: an application with the client id '{clientId.Trim()}' already exists. Give its id to change it.";
            }

            state = new OpenIdApplicationState
            {
                ClientId = clientId.Trim(),
                Type = OpenIddictConstants.ClientTypes.Public,
                ConsentType = OpenIddictConstants.ConsentTypes.Explicit,
            };
        }
        else
        {
            var (application, error) = await OpenIdToolSupport.FindAsync(manager, id, null, cancellationToken);

            if (error is not null)
            {
                return $"Nothing was saved: {error}";
            }

            state = await OpenIdToolSupport.ReadAsync(manager, application, cancellationToken);

            if (!string.IsNullOrWhiteSpace(clientId) && !string.Equals(clientId.Trim(), state.ClientId, StringComparison.Ordinal))
            {
                return "Nothing was saved: the client id of an existing application can't be changed. Create a new application instead.";
            }
        }

        var wasConfidential = string.Equals(state.Type, OpenIddictConstants.ClientTypes.Confidential, StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(type))
        {
            type = type.Trim().ToLowerInvariant();

            if (type is not (OpenIddictConstants.ClientTypes.Public or OpenIddictConstants.ClientTypes.Confidential))
            {
                return "Nothing was saved: type must be public or confidential.";
            }

            state.Type = type;
        }

        // The secret is typed on the page, never in chat: a client that becomes confidential here would have none.
        if (string.Equals(state.Type, OpenIddictConstants.ClientTypes.Confidential, StringComparison.OrdinalIgnoreCase) && (isNew || !wasConfidential))
        {
            return "Nothing was saved: a confidential client needs a client secret, which is typed on the OpenID Applications page, never in chat. Create or change it there, or make it a public client.";
        }

        if (!string.IsNullOrWhiteSpace(consentType))
        {
            consentType = consentType.Trim().ToLowerInvariant();

            if (!OpenIdToolSupport.ConsentTypes.Contains(consentType))
            {
                return $"Nothing was saved: consentType must be one of {string.Join(", ", OpenIdToolSupport.ConsentTypes)}.";
            }

            state.ConsentType = consentType;
        }

        if (!string.IsNullOrWhiteSpace(displayName))
        {
            state.DisplayName = displayName.Trim();
        }

        var problems = new List<string>();

        state.RedirectUris = ReadUris(redirectUris, state.RedirectUris, "redirectUris", problems);
        state.PostLogoutRedirectUris = ReadUris(postLogoutRedirectUris, state.PostLogoutRedirectUris, "postLogoutRedirectUris", problems);

        if (flows is not null)
        {
            var unknown = flows.Where(flow => !OpenIdToolSupport.Flows.Contains(flow, StringComparer.OrdinalIgnoreCase)).ToList();

            if (unknown.Count > 0)
            {
                problems.Add($"{string.Join(", ", unknown)} {(unknown.Count == 1 ? "is not a flow" : "are not flows")}; the flows are {string.Join(", ", OpenIdToolSupport.Flows)}.");
            }

            state.Flows = [.. OpenIdToolSupport.Flows.Where(flow => flows.Contains(flow, StringComparer.OrdinalIgnoreCase))];
        }

        if (endpoints is not null)
        {
            var unknown = endpoints.Where(endpoint => !OpenIdToolSupport.Endpoints.Contains(endpoint, StringComparer.OrdinalIgnoreCase)).ToList();

            if (unknown.Count > 0)
            {
                problems.Add($"{string.Join(", ", unknown)} {(unknown.Count == 1 ? "is not an endpoint" : "are not endpoints")}; the endpoints are {string.Join(", ", OpenIdToolSupport.Endpoints)}.");
            }

            state.Endpoints = [.. OpenIdToolSupport.Endpoints.Where(endpoint => endpoints.Contains(endpoint, StringComparer.OrdinalIgnoreCase))];
        }

        if (scopes is not null)
        {
            var scopeManager = services.GetService<IOpenIdScopeManager>();

            foreach (var scope in scopes.Where(scope => !string.IsNullOrWhiteSpace(scope)))
            {
                // The standard scopes (openid, profile, email, roles, offline_access) are not stored scopes.
                if (!_standardScopes.Contains(scope.Trim()) && (scopeManager is null || await scopeManager.FindByNameAsync(scope.Trim(), cancellationToken) is null))
                {
                    problems.Add($"there is no scope '{scope.Trim()}'; listOpenIdScopes lists them.");
                }
            }

            state.Scopes = [.. scopes.Where(scope => !string.IsNullOrWhiteSpace(scope)).Select(scope => scope.Trim()).Distinct(StringComparer.Ordinal)];
        }

        if (roles is not null)
        {
            var roleNames = await (services.GetService<IRoleService>()?.GetRoleNamesAsync() ?? Task.FromResult<IEnumerable<string>>([]));

            foreach (var role in roles.Where(role => !roleNames.Contains(role, StringComparer.OrdinalIgnoreCase)))
            {
                problems.Add($"there is no role '{role}'.");
            }

            state.Roles = [.. roleNames.Where(role => roles.Contains(role, StringComparer.OrdinalIgnoreCase))];
        }

        if (requirePkce is not null)
        {
            state.RequirePkce = requirePkce.Value;
        }

        if (requirePar is not null)
        {
            state.RequirePushedAuthorizationRequests = requirePar.Value;
        }

        if (state.Flows.Count == 0)
        {
            problems.Add("an application needs at least one flow.");
        }

        if (problems.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", problems)}";
        }

        IList<string> errors;

        try
        {
            errors = await RecipeStepRunner.RunAsync(services, "OpenIdApplication", BuildStep(state));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"Nothing was saved: the application was not valid ({ex.Message}).";
        }

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        var saved = await manager.FindByClientIdAsync(state.ClientId, cancellationToken);

        if (saved is null)
        {
            return "Nothing was saved: the OpenID application step did not run. The OpenID Management feature may be off.";
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            created = isNew,
            application = OpenIdToolSupport.Describe(services, await OpenIdToolSupport.ReadAsync(manager, saved, cancellationToken)),
            note = wasConfidential ? "The client keeps its secret; a person rotates it on the Applications page." : null,
        });
    }

    private static readonly HashSet<string> _standardScopes = new(StringComparer.Ordinal)
    {
        OpenIddictConstants.Scopes.OpenId,
        OpenIddictConstants.Scopes.Profile,
        OpenIddictConstants.Scopes.Email,
        OpenIddictConstants.Scopes.Phone,
        OpenIddictConstants.Scopes.Roles,
        OpenIddictConstants.Scopes.OfflineAccess,
    };

    private static List<string> ReadUris(List<string> given, List<string> current, string name, List<string> problems)
    {
        if (given is null)
        {
            return current;
        }

        var uris = new List<string>();

        foreach (var value in given.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()))
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out _) || value.Contains(' ', StringComparison.Ordinal))
            {
                problems.Add($"'{value}' in {name} is not an absolute URI.");

                continue;
            }

            uris.Add(value);
        }

        return uris;
    }

    // The JSON of Orchard Core's OpenIdApplication recipe step, with no client secret: an existing client keeps its own.
    private static JsonObject BuildStep(OpenIdApplicationState state)
        => new()
        {
            ["name"] = "OpenIdApplication",
            ["ClientId"] = state.ClientId,
            ["DisplayName"] = state.DisplayName,
            ["Type"] = state.Type,
            ["ConsentType"] = state.ConsentType,
            ["RedirectUris"] = string.Join(' ', state.RedirectUris),
            ["PostLogoutRedirectUris"] = string.Join(' ', state.PostLogoutRedirectUris),
#pragma warning disable CA1507 // The recipe step's JSON property name, not this tool's Name.
            ["RoleEntries"] = new JsonArray([.. state.Roles.Select(role => (JsonNode)new JsonObject { ["Name"] = role })]),
            ["ScopeEntries"] = new JsonArray([.. state.Scopes.Select(scope => (JsonNode)new JsonObject { ["Name"] = scope })]),
#pragma warning restore CA1507
            ["AllowAuthorizationCodeFlow"] = state.Flows.Contains(OpenIdToolSupport.AuthorizationCodeFlow),
            ["AllowClientCredentialsFlow"] = state.Flows.Contains(OpenIdToolSupport.ClientCredentialsFlow),
            ["AllowHybridFlow"] = state.Flows.Contains(OpenIdToolSupport.HybridFlow),
            ["AllowImplicitFlow"] = state.Flows.Contains(OpenIdToolSupport.ImplicitFlow),
            ["AllowPasswordFlow"] = state.Flows.Contains(OpenIdToolSupport.PasswordFlow),
            ["AllowRefreshTokenFlow"] = state.Flows.Contains(OpenIdToolSupport.RefreshTokenFlow),
            ["AllowLogoutEndpoint"] = state.Endpoints.Contains(OpenIdToolSupport.LogoutEndpoint),
            ["AllowIntrospectionEndpoint"] = state.Endpoints.Contains(OpenIdToolSupport.IntrospectionEndpoint),
            ["AllowRevocationEndpoint"] = state.Endpoints.Contains(OpenIdToolSupport.RevocationEndpoint),
            ["RequireProofKeyForCodeExchange"] = state.RequirePkce,
            ["RequirePushedAuthorizationRequests"] = state.RequirePushedAuthorizationRequests,
        };
}

/// <summary>
/// Deletes an OpenID client, as the Delete action of the Applications admin page does. Every app that signs in with it
/// stops working.
/// </summary>
public sealed class DeleteOpenIdApplicationTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteOpenIdApplication";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The id of the application, from listOpenIdApplications." },
        "clientId": { "type": "string", "description": "The client id, to find the application or to check the id." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes an OpenID client; every app that signs in with it stops working. It cannot be undone.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OpenIdPermissions.ManageApplications))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("id", out var id);
        arguments.TryGetFirstString("clientId", out var clientId);

        var manager = services.GetRequiredService<IOpenIdApplicationManager>();
        var (application, error) = await OpenIdToolSupport.FindAsync(manager, id, clientId, cancellationToken);

        if (error is not null)
        {
            return $"Nothing was deleted: {error}";
        }

        var state = await OpenIdToolSupport.ReadAsync(manager, application, cancellationToken);

        await manager.DeleteAsync(application, cancellationToken);

        return AgentToolResults.Json(new
        {
            deleted = true,
            id = state.Id,
            clientId = state.ClientId,
            displayName = state.DisplayName,
        });
    }
}

/// <summary>
/// Creates or changes an OpenID scope, as the Scopes admin page does: name, display name, description and resources;
/// the resource that names this tenant (<c>oct:{tenant}</c>) is refused, as on the page.
/// </summary>
public sealed class SaveOpenIdScopeTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveOpenIdScope";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The scope's name, as clients ask for it. A new name creates a scope." },
        "displayName": { "type": "string", "description": "The name people see on the consent page." },
        "description": { "type": "string", "description": "What the scope gives access to." },
        "resources": { "type": "array", "items": { "type": "string" }, "description": "The audiences (resource servers) the scope's tokens are for. Replaces the list; leave it out to keep it." }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes an OpenID scope: name, display name, description and resources.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OpenIdPermissions.ManageScopes))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            return "Nothing was saved: give the scope's name.";
        }

        if (!AgentToolArguments.TryReadStrings(arguments, "resources", out var resources))
        {
            return "Nothing was saved: resources must be a list.";
        }

        name = name.Trim();
        arguments.TryGetFirstString("displayName", out var displayName);
        arguments.TryGetFirstString("description", out var description);

        var tenantResource = "oct:" + services.GetRequiredService<ShellSettings>().Name;

        if (resources?.Any(resource => resource.Contains(tenantResource, StringComparison.OrdinalIgnoreCase)) == true)
        {
            return $"Nothing was saved: the resources can't contain {tenantResource}, which names this tenant.";
        }

        var manager = services.GetRequiredService<IOpenIdScopeManager>();
        var scope = await manager.FindByNameAsync(name, cancellationToken);
        var descriptor = new OpenIdScopeDescriptor();

        if (scope is not null)
        {
            await manager.PopulateAsync(descriptor, scope, cancellationToken);
        }

        descriptor.Name = name;

        if (displayName is not null)
        {
            descriptor.DisplayName = displayName.Trim();
        }

        if (description is not null)
        {
            descriptor.Description = description.Trim();
        }

        if (resources is not null)
        {
            descriptor.Resources.Clear();
            descriptor.Resources.UnionWith(resources.Where(resource => !string.IsNullOrWhiteSpace(resource)).Select(resource => resource.Trim()));
        }

        try
        {
            if (scope is null)
            {
                await manager.CreateAsync(descriptor, cancellationToken);
            }
            else
            {
                await manager.UpdateAsync(scope, descriptor, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"Nothing was saved: the scope was not valid ({ex.Message}).";
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            created = scope is null,
            name = descriptor.Name,
            displayName = descriptor.DisplayName,
            description = descriptor.Description,
            resources = descriptor.Resources.Order(StringComparer.Ordinal).ToArray(),
        });
    }
}

/// <summary>
/// Deletes an OpenID scope, as the Delete action of the Scopes admin page does. Clients that ask for it can no longer get it.
/// </summary>
public sealed class DeleteOpenIdScopeTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteOpenIdScope";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The scope's name, from listOpenIdScopes." }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes an OpenID scope; clients that ask for it can no longer get it. It cannot be undone.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OpenIdPermissions.ManageScopes))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            return "Nothing was deleted: give the scope's name. Use listOpenIdScopes to find it.";
        }

        var manager = services.GetRequiredService<IOpenIdScopeManager>();
        var scope = await manager.FindByNameAsync(name.Trim(), cancellationToken);

        if (scope is null)
        {
            return $"Nothing was deleted: there is no OpenID scope named '{name.Trim()}'. Use listOpenIdScopes to find it.";
        }

        await manager.DeleteAsync(scope, cancellationToken);

        return AgentToolResults.Json(new { deleted = true, name = name.Trim() });
    }
}
