using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Entities;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.AI.Agent.Notifications;

/// <summary>
/// What the notification preference tools share: the methods the site can notify by, the notification types, and the
/// signed-in user's preferences, read and written the way the Notifications card of the user's profile does (with
/// <see cref="NotificationTypePreferences"/>, stored as the user's <see cref="UserNotificationPreferencesPart"/>).
/// </summary>
internal static class NotificationPreferenceSupport
{
    public static async Task<(User User, string Error)> GetCallerAsync(IServiceProvider services)
    {
        var userId = AgentToolAuthorization.GetCaller(services)?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return (null, AIToolCallerAuthorization.NotAllowedMessage);
        }

        return await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(userId) is User user
            ? (user, null)
            : (null, "Nothing was done: your account was not found.");
    }

    public static List<INotificationMethodProvider> GetMethods(IServiceProvider services)
        => [.. services.GetServices<INotificationMethodProvider>()];

    public static List<NotificationTypeDescriptor> GetTypes(IServiceProvider services)
        => services.GetService<IOptions<NotificationTypeOptions>>()?.Value.Types.Values.ToList() ?? [];

    public static object Describe(IServiceProvider services, UserNotificationPreferencesPart part)
    {
        var methods = GetMethods(services);
        var optout = part.Optout ?? [];
        var localizerFactory = services.GetService<IStringLocalizerFactory>();

        return new
        {
            methods = methods.Select(method => new
            {
                method = method.Method,
                name = method.Name.Value,
                on = !optout.Contains(method.Method, StringComparer.OrdinalIgnoreCase),
            }).ToList(),
            types = GetTypes(services).Select(type => new
            {
                type = type.Name,
                name = localizerFactory is null ? type.Name : localizerFactory.Localize(type.DisplayName)?.Value ?? type.Name,
                enabledMethods = methods
                    .Where(method => NotificationTypePreferences.IsMethodEnabledForType(part, type, method.Method))
                    .Select(method => method.Method)
                    .ToArray(),
            }).ToList(),
            note = "A method turned off overall stays off for every type.",
        };
    }
}

/// <summary>
/// Shows the signed-in user's notification methods (which are on) and, for each type of notification, which methods
/// it uses. Only the caller's own preferences.
/// </summary>
public sealed class GetMyNotificationPreferencesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMyNotificationPreferences";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","properties":{},"additionalProperties":false}""");

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows your notification methods (which are on) and, for each type of notification, which methods it uses.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var (user, error) = await NotificationPreferenceSupport.GetCallerAsync(arguments.Services);

        if (error is not null)
        {
            return error;
        }

        return AgentToolResults.Json(NotificationPreferenceSupport.Describe(arguments.Services, user.GetOrCreate<UserNotificationPreferencesPart>()));
    }
}

/// <summary>
/// Turns the signed-in user's notification methods on or off, overall or for one type of notification, as the
/// Notifications card of their profile does. Only the caller's own preferences.
/// </summary>
public sealed class SetMyNotificationPreferencesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setMyNotificationPreferences";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "methods": { "type": "array", "items": { "type": "string" }, "description": "The methods that are on overall, from getMyNotificationPreferences. Replaces the list; leave it out to keep it." },
        "types": { "type": "object", "description": "For one or more notification types, the methods that are on for that type: {\"type name\": [\"Email\"]}. Types left out keep their choice." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Turns your notification methods on or off, overall or for one type of notification, as the Notifications card of your profile does.";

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
        var (user, error) = await NotificationPreferenceSupport.GetCallerAsync(services);

        if (error is not null)
        {
            return error;
        }

        if (!AgentToolArguments.TryReadStrings(arguments, "methods", out var methods) ||
            !AgentToolArguments.TryReadJsonObject(arguments, "types", out var types))
        {
            return "Nothing was changed: methods must be a list and types an object of method lists by type name.";
        }

        if (methods is null && (types is null || types.Count == 0))
        {
            return "Nothing was changed: give methods, types, or both.";
        }

        var providers = NotificationPreferenceSupport.GetMethods(services);
        var known = providers.Select(provider => provider.Method).ToArray();
        var problems = new List<string>();

        foreach (var method in methods ?? [])
        {
            if (!known.Contains(method, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add($"'{method}' is not a notification method of this site; the methods are {string.Join(", ", known)}.");
            }
        }

        var notificationTypes = NotificationPreferenceSupport.GetTypes(services);
        var typeChanges = new List<(NotificationTypeDescriptor Type, string[] Methods)>();

        foreach (var entry in types ?? [])
        {
            var type = notificationTypes.FirstOrDefault(candidate => string.Equals(candidate.Name, entry.Key, StringComparison.OrdinalIgnoreCase));

            if (type is null)
            {
                problems.Add($"'{entry.Key}' is not a notification type; getMyNotificationPreferences lists them.");

                continue;
            }

            var typeMethods = (entry.Value as JsonArray)?
                .Select(node => node?.GetValue<string>())
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToArray();

            if (typeMethods is null)
            {
                problems.Add($"the methods of '{entry.Key}' must be a list.");

                continue;
            }

            problems.AddRange(typeMethods
                .Where(method => !known.Contains(method, StringComparer.OrdinalIgnoreCase))
                .Select(method => $"'{method}' is not a notification method of this site."));

            typeChanges.Add((type, typeMethods));
        }

        if (problems.Count > 0)
        {
            return $"Nothing was changed: {string.Join(" ", problems)}";
        }

        var part = user.GetOrCreate<UserNotificationPreferencesPart>();

        // As the Notifications card: the sorted methods stay, and every method not turned on is opted out.
        if (methods is not null)
        {
            part.Methods ??= [.. known];
            part.Optout = [.. known.Where(method => !methods.Contains(method, StringComparer.OrdinalIgnoreCase))];
        }

        foreach (var (type, typeMethods) in typeChanges)
        {
            NotificationTypePreferences.SetEnabledMethods(part, type, known, typeMethods);
        }

        user.Put(part);

        var result = await services.GetRequiredService<UserManager<IUser>>().UpdateAsync(user);

        if (!result.Succeeded)
        {
            return $"Nothing was changed: {string.Join(" ", result.Errors.Select(identityError => identityError.Description))}".TrimEnd();
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            preferences = NotificationPreferenceSupport.Describe(services, part),
        });
    }
}
