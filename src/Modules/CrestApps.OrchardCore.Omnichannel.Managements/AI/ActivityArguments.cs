using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Calendars;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Reads the activity arguments the CRM tools share: the follow-up choices a disposition's subject actions take (due
/// time, preparation notes, calendar), and a user given by id or user name.
/// </summary>
internal static class ActivityArguments
{
    /// <summary>
    /// The JSON schema of the <c>followUps</c> argument.
    /// </summary>
    public const string FollowUpsSchema =
    """
    {
      "type": "array",
      "description": "Choices for the follow-up activities the disposition's subject actions create, by action id (see listSubjectFlows or getOmnichannelActivity). Leave out an action to use its defaults.",
      "items": {
        "type": "object",
        "properties": {
          "actionId": { "type": "string", "description": "The subject action's id." },
          "scheduledAt": { "type": "string", "description": "When the follow-up is due, in the user's time zone (ISO 8601, such as 2026-11-18T09:00)." },
          "preparationNotes": { "type": "string", "description": "Notes for whoever works the follow-up." },
          "addToCalendar": { "type": "boolean", "description": "Whether the follow-up goes on its assignee's calendar." }
        },
        "required": ["actionId"],
        "additionalProperties": false
      }
    }
    """;

    /// <summary>
    /// Reads the <c>followUps</c> argument.
    /// </summary>
    /// <returns>The due times (UTC), preparation notes and calendar choices by action id, or the error to answer with.</returns>
    public static async Task<(string Error, Dictionary<string, DateTime?> Dates, Dictionary<string, string> Notes, HashSet<string> Calendar)> ReadFollowUpsAsync(
        IServiceProvider services,
        AIFunctionArguments arguments)
    {
        var dates = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
        var notes = new Dictionary<string, string>(StringComparer.Ordinal);
        var calendar = new HashSet<string>(StringComparer.Ordinal);

        if (!arguments.TryGetValue("followUps", out var value) || value is null)
        {
            return (null, dates, notes, calendar);
        }

        var node = value switch
        {
            JsonNode json => json,
            JsonElement element => JsonNode.Parse(element.GetRawText()),
            string text => JsonNode.Parse(text),
            _ => JsonSerializer.SerializeToNode(value),
        };

        if (node is not JsonArray items)
        {
            return ("followUps must be a list of objects with actionId.", dates, notes, calendar);
        }

        var localClock = services.GetRequiredService<ILocalClock>();

        foreach (var item in items.OfType<JsonObject>())
        {
            if (!AIModuleTools.TryReadText(item, "actionId", out var actionId) || string.IsNullOrWhiteSpace(actionId))
            {
                return ("every follow-up needs its actionId.", dates, notes, calendar);
            }

            actionId = actionId.Trim();

            if (AIModuleTools.TryReadText(item, "scheduledAt", out var scheduledAt) && !string.IsNullOrWhiteSpace(scheduledAt))
            {
                if (!DateTime.TryParse(scheduledAt, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
                {
                    return ($"the follow-up '{actionId}' has a scheduledAt that is not a date and time such as 2026-11-18T09:00.", dates, notes, calendar);
                }

                dates[actionId] = DateTime.SpecifyKind(await localClock.ToUtcLenientAsync(DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified)), DateTimeKind.Utc);
            }

            if (AIModuleTools.TryReadText(item, "preparationNotes", out var preparation) && !string.IsNullOrWhiteSpace(preparation))
            {
                notes[actionId] = preparation.Trim();
            }

            if (AIModuleTools.TryReadBool(item, "addToCalendar", out var addToCalendar) && addToCalendar == true)
            {
                calendar.Add(actionId);
            }
        }

        return (null, dates, notes, calendar);
    }

    /// <summary>
    /// Finds a user by id, then by user name.
    /// </summary>
    /// <returns>The user's id and user name, or <see langword="null"/> when no user matches.</returns>
    public static async Task<(string Id, string UserName)?> FindUserAsync(IServiceProvider services, string idOrUserName)
    {
        if (string.IsNullOrWhiteSpace(idOrUserName))
        {
            return null;
        }

        var userManager = services.GetRequiredService<UserManager<IUser>>();
        var user = await userManager.FindByIdAsync(idOrUserName.Trim()) ?? await userManager.FindByNameAsync(idOrUserName.Trim());

        if (user is null)
        {
            return null;
        }

        return (await userManager.GetUserIdAsync(user), await userManager.GetUserNameAsync(user));
    }

    /// <summary>
    /// Gets the display name of the caller, or their user name.
    /// </summary>
    public static async Task<string> GetDisplayNameAsync(IServiceProvider services, System.Security.Claims.ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var userManager = services.GetService<UserManager<IUser>>();
        var displayNameProvider = services.GetService<CrestApps.OrchardCore.Users.IDisplayNameProvider>();
        var user = userManager is null ? null : await userManager.GetUserAsync(caller);

        if (user is not null && displayNameProvider is not null)
        {
            var displayName = await displayNameProvider.GetAsync(user, cancellationToken);

            if (!string.IsNullOrWhiteSpace(displayName))
            {
                return displayName;
            }
        }

        return caller.Identity?.Name;
    }
}
