using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Lti.Core.Launch;
using CrestApps.OrchardCore.Learning.Lti.Core.Services;
using CrestApps.OrchardCore.Learning.Lti.Models;
using CrestApps.OrchardCore.Learning.Lti.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.Lti.AITools;

/// <summary>
/// The base of the external tool AI tools. They need <see cref="LearningLtiPermissions.ManageExternalTools"/>, as the
/// External tools pages do, and never return the subject salt, a key or a secret.
/// </summary>
internal abstract class ExternalToolToolBase : LearningToolBase
{
    /// <inheritdoc />
    protected override Permission Permission => LearningLtiPermissions.ManageExternalTools;

    /// <summary>
    /// Finds a tool by its id or its name, or says why it can't: none has it, or several share the name.
    /// </summary>
    protected static async Task<(ExternalTool Tool, string Problem)> FindToolAsync(IServiceProvider services, string idOrName, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(idOrName))
        {
            var manager = services.GetRequiredService<IExternalToolManager>();

            if (await manager.FindByIdAsync(idOrName, cancellationToken) is { } found)
            {
                return (found, null);
            }

            var named = (await manager.GetAllAsync(cancellationToken)).Where(tool => string.Equals(tool.Name, idOrName, StringComparison.OrdinalIgnoreCase)).ToArray();

            if (named.Length > 1)
            {
                return (null, $"{named.Length} external tools are named '{idOrName}'. Ask which one is meant and give its id: {string.Join("; ", named.Select(tool => $"{tool.ItemId} (client id {tool.ClientId})"))}.");
            }

            if (named.Length == 1)
            {
                return (named[0], null);
            }
        }

        return (null, $"no external tool has the id or name '{idOrName}'.");
    }

    /// <summary>
    /// Describes a tool without its subject salt.
    /// </summary>
    protected static async Task<object> DescribeAsync(IServiceProvider services, ExternalTool tool)
    {
        var values = await ExternalToolEditor.ReadAsync(tool, services.GetRequiredService<ExternalToolClients>());

        return new
        {
            id = tool.ItemId,
            name = tool.Name,
            description = tool.Description,
            enabled = tool.Enabled,
            clientId = tool.ClientId,
            deploymentId = tool.DeploymentId,
            loginInitiationUrl = tool.LoginInitiationUrl,
            targetLinkUri = tool.TargetLinkUri,
            deepLinkingUrl = tool.DeepLinkingUrl,
            jwksUrl = tool.JwksUrl,
            hasPastedKeySet = !string.IsNullOrWhiteSpace(values.KeySet),
            redirectUris = (values.RedirectUris ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            customParameters = tool.CustomParameters,
            privacyLevel = tool.PrivacyLevel.ToString(),
            allowNamesAndRoles = tool.AllowNamesAndRoles,
            allowGrades = tool.AllowGrades,
        };
    }
}

/// <summary>
/// Lists the registered LTI tools, as the External tools page does, without their subject salt or keys.
/// </summary>
internal sealed class ListExternalToolsTool : ExternalToolToolBase
{
    public const string TheName = "listExternalTools";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the registered LTI external tools with their name, whether enabled, privacy level, roster and grade access, client and deployment ids, and URLs. It never shows the subject salt or any key.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var tools = (await services.GetRequiredService<IExternalToolManager>().GetAllAsync(cancellationToken))
            .OrderBy(tool => tool.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (tools.Count == 0)
        {
            return "No external tool is registered.";
        }

        var rows = new List<object>();

        foreach (var tool in tools)
        {
            rows.Add(await DescribeAsync(services, tool));
        }

        return Json(new { tools = rows });
    }
}

/// <summary>
/// Registers or changes an LTI tool as the External tools editor does, with its checks, and writes its OpenID
/// application. Only what is given changes on an existing tool.
/// </summary>
internal sealed class SaveExternalToolTool : ExternalToolToolBase
{
    public const string TheName = "saveExternalTool";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Registers a new LTI 1.3 tool, or changes one by id or name: name, description, client and deployment ids, login initiation, launch (target link), deep-linking and JWKS URLs, redirect URIs, custom parameters, privacy level, roster and grade access, enabled. Only what is given changes on an existing tool. Returns the platform details to give the tool. Keys are never typed in the chat.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "tool": { "type": "string", "description": "Optional. The id or name of the tool to change; leave out to register a new one." },
            "name": { "type": "string" },
            "description": { "type": "string" },
            "clientId": { "type": "string" },
            "deploymentId": { "type": "string", "description": "Optional for a new tool: one is made." },
            "loginInitiationUrl": { "type": "string", "description": "https:// address." },
            "targetLinkUri": { "type": "string", "description": "The launch address, https://." },
            "deepLinkingUrl": { "type": "string" },
            "jwksUrl": { "type": "string", "description": "Where the tool publishes its public keys." },
            "redirectUris": { "type": "array", "items": { "type": "string" }, "description": "Where the tool receives its launches; replaces the list." },
            "customParameters": { "type": "string", "description": "One name=value a line." },
            "privacyLevel": { "type": "string", "enum": ["Anonymous", "Name", "NameAndEmail"] },
            "allowNamesAndRoles": { "type": "boolean" },
            "allowGrades": { "type": "boolean" },
            "enabled": { "type": "boolean" }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IExternalToolManager>();
        var clients = services.GetRequiredService<ExternalToolClients>();
        var key = Read(arguments, "tool");
        var (tool, notFound) = key is null ? (await manager.NewAsync(cancellationToken: cancellationToken), null) : await FindToolAsync(services, key, cancellationToken);

        if (tool is null)
        {
            return $"Nothing was saved: {notFound}";
        }

        var isNew = key is null;
        var model = await ExternalToolEditor.ReadAsync(tool, clients);

        if (isNew)
        {
            model.Enabled = true;
            model.DeploymentId ??= global::OrchardCore.IdGenerator.GenerateId();
        }

        model.Name = Read(arguments, "name") ?? model.Name;
        model.Description = Read(arguments, "description") ?? model.Description;
        model.ClientId = Read(arguments, "clientId") ?? model.ClientId;
        model.DeploymentId = Read(arguments, "deploymentId") ?? model.DeploymentId;
        model.LoginInitiationUrl = Read(arguments, "loginInitiationUrl") ?? model.LoginInitiationUrl;
        model.TargetLinkUri = Read(arguments, "targetLinkUri") ?? model.TargetLinkUri;
        model.DeepLinkingUrl = Read(arguments, "deepLinkingUrl") ?? model.DeepLinkingUrl;
        model.JwksUrl = Read(arguments, "jwksUrl") ?? model.JwksUrl;
        model.CustomParameters = Read(arguments, "customParameters") ?? model.CustomParameters;
        model.AllowNamesAndRoles = ReadBool(arguments, "allowNamesAndRoles") ?? model.AllowNamesAndRoles;
        model.AllowGrades = ReadBool(arguments, "allowGrades") ?? model.AllowGrades;
        model.Enabled = ReadBool(arguments, "enabled") ?? model.Enabled;

        if (ReadList(arguments, "redirectUris") is { } redirectUris)
        {
            model.RedirectUris = string.Join(Environment.NewLine, redirectUris);
        }

        if (Read(arguments, "privacyLevel") is { } privacy)
        {
            if (!Enum.TryParse<LtiPrivacyLevel>(privacy, ignoreCase: true, out var level))
            {
                return $"Nothing was saved: '{privacy}' is not a privacy level. Use Anonymous, Name or NameAndEmail.";
            }

            model.PrivacyLevel = level;
        }

        ExternalToolEditor.Apply(tool, model, clients);

        var (errors, clientError) = await services.GetRequiredService<ExternalToolEditor>().SaveAsync(tool, isNew);

        if (errors.Count > 0)
        {
            // A refused change is forgotten, so a later change in the same chat message reads the tool as stored.
            if (!isNew)
            {
                services.GetService<YesSqlSession>()?.Detach(tool, LtiConstants.CollectionName);
            }

            return "Nothing was saved: " + string.Join(" ", errors);
        }

        var platform = await services.GetRequiredService<ILtiPlatform>().GetAsync();

        return Json(new
        {
            message = clientError is not null
                ? $"The tool was saved, but its OpenID application could not be: {clientError}"
                : isNew ? "The tool is registered. Give it the platform details below." : "The tool is updated.",
            tool = await DescribeAsync(services, tool),
            platform = new
            {
                issuer = platform.Issuer,
                authorizationEndpoint = platform.AuthorizationEndpoint,
                tokenEndpoint = platform.TokenEndpoint,
                jwksUrl = platform.JwksUrl,
                deepLinkingReturnUrl = platform.DeepLinkingReturnUrl,
            },
        });
    }
}

/// <summary>
/// Deletes an LTI tool as the External tools page does; its OpenID application goes with it and its course items no
/// longer launch.
/// </summary>
internal sealed class DeleteExternalToolTool : ExternalToolToolBase
{
    public const string TheName = "deleteExternalTool";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Deletes an LTI external tool by id or name, with its OpenID application. Its course items no longer launch.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "tool": { "type": "string", "description": "The id or name of the tool." }
          },
          "required": ["tool"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var key = Read(arguments, "tool");
        var (tool, notFound) = await FindToolAsync(services, key, cancellationToken);

        if (tool is null)
        {
            return $"Nothing was deleted: {notFound}";
        }

        if (!await services.GetRequiredService<IExternalToolManager>().DeleteAsync(tool, cancellationToken))
        {
            return "Nothing was deleted: the tool could not be deleted.";
        }

        return Json(new { message = "The tool is deleted with its OpenID application. Its course items no longer launch.", name = tool.Name });
    }
}
