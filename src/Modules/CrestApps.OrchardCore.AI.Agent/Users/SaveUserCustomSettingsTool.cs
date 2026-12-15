using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.AI.Agent.Users;

/// <summary>
/// Changes one of a user's custom user settings (a content type with the CustomUserSettings stereotype), the way the
/// settings card of the user's Edit page does: the permission to edit the user (or one's own account), the permission
/// of the settings type, the settings item merged with the given parts, the content handlers' validation, and the item
/// stored in the user's properties under the type name. <c>getUser</c> reads the settings.
/// </summary>
public sealed class SaveUserCustomSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveUserCustomSettings";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "userId": {
          "type": "string",
          "description": "The ID of the user, from listUsers or getUser."
        },
        "settingsType": {
          "type": "string",
          "description": "The technical name of the custom user settings type, as getUser's customSettings names it."
        },
        "settings": {
          "type": "object",
          "description": "The parts and fields to change, keyed by part name and then by field, in the shape getUser returns them, for example {\"Preferences\":{\"Newsletter\":{\"Value\":true}}}. Parts and fields left out keep their values."
        }
      },
      "required": ["userId", "settingsType", "settings"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes one of a user's custom user settings: send the parts and fields to change in the shape getUser returns them. Needs the permission to edit the user and the permission of that settings type.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = AgentToolAuthorization.GetCaller(services);

        if (caller is null)
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("userId", out var userId);
        arguments.TryGetFirstString("settingsType", out var settingsTypeName);

        if (!AgentToolArguments.TryReadJsonObject(arguments, "settings", out var settings) || settings is null || settings.Count == 0)
        {
            return "Nothing was saved: settings must be an object of the parts and fields to change, as getUser returns them.";
        }

        var (user, error) = await UserToolAccess.FindAsync(services, userId, UsersPermissions.EditUsers);

        if (error is not null)
        {
            return error;
        }

        // As on the Edit page, a person changes their own account only with the permission for it.
        if (UserToolAccess.IsCaller(caller, user) && !await AgentToolAuthorization.IsAuthorizedAsync(services, UsersPermissions.EditOwnUser))
        {
            return "Nothing was saved: you are not allowed to change your own user information.";
        }

        var customUserSettingsService = services.GetService<CustomUserSettingsService>();
        var settingsType = customUserSettingsService is null || string.IsNullOrWhiteSpace(settingsTypeName)
            ? null
            : await customUserSettingsService.GetSettingsTypeAsync(settingsTypeName.Trim());

        if (settingsType is null)
        {
            var names = customUserSettingsService is null ? [] : (await customUserSettingsService.GetAllSettingsTypeNamesAsync()).ToList();

            return names.Count == 0
                ? "Nothing was saved: this site has no custom user settings (a content type with the CustomUserSettings stereotype and the Custom User Settings feature)."
                : $"Nothing was saved: there is no custom user settings type '{settingsTypeName}'. The types are: {string.Join(", ", names)}.";
        }

        // The card of a settings type shows only to a caller who holds that type's permission.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.CreateManageOwnCustomUserSettings(settingsType.Name)))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var contentItem = await customUserSettingsService.GetSettingsAsync(user, settingsType);
        var problem = ContentPartsGuard.FindProblem(settingsType, settings, contentItem);

        if (problem is not null)
        {
            return $"Nothing was saved: {problem}";
        }

        // The settings are sent as the parts of a content item of the type; the parts of the item merge them.
        var payload = new JsonObject
        {
            [nameof(ContentItem.ContentType)] = settingsType.Name,
        };

        foreach (var part in settings)
        {
            payload[part.Key] = part.Value?.DeepClone();
        }

        var preparation = services.GetService<ContentItemPreparationService>();

        if (preparation is null)
        {
            return "Nothing was saved: the content tools that read the settings' parts are off on this site (they need the Contents feature).";
        }

        contentItem = await preparation.PrepareAsync(settingsType, payload, contentItem, cancellationToken);

        if (await ContentPartsGuard.IsContentRefusedAsync(services, contentItem))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var validation = await services.GetRequiredService<IContentManager>().ValidateAsync(contentItem);

        if (!validation.Succeeded)
        {
            return $"Nothing was saved: {string.Join(" ", validation.Errors.Select(validationError => validationError.ErrorMessage))}".TrimEnd();
        }

        var previous = user.Properties[settingsType.Name]?.DeepClone();
        var stored = JObject.FromObject(contentItem);

        user.Properties[settingsType.Name] = stored;

        var result = await services.GetRequiredService<UserManager<IUser>>().UpdateAsync(user);

        if (!result.Succeeded)
        {
            // The loaded user is shared with the rest of the request, so the refused change is taken back.
            if (previous is null)
            {
                user.Properties.Remove(settingsType.Name);
            }
            else
            {
                user.Properties[settingsType.Name] = previous;
            }

            return $"Nothing was saved: {string.Join(" ", result.Errors.Select(identityError => identityError.Description))}".TrimEnd();
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            userId = user.UserId,
            userName = user.UserName,
            settingsType = settingsType.Name,
            settings = UserToolProjection.GetParts((JsonObject)stored),
            adminUrl = UserToolAccess.GetAdminUrl(services, "Edit", user.UserId),
        });
    }
}
