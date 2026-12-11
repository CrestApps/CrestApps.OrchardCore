using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.DisplayManagement.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.AI.Agent.Users;

/// <summary>
/// Creates a user, or updates the user name, email, phone number, time zone and culture of a user, the way the Create
/// and Edit pages of the Users admin area do: the same permission on the user, the same site settings that lock a
/// field, the same phone number check, and the user service and manager to validate and store. A new user has no
/// password: no password passes through chat, and the set-password e-mail waits for Orchard Core (issue 1412, D5), so
/// the person sets one with "Forgot password" or an administrator sets it on the page. It takes no role.
/// </summary>
public sealed class SaveUserTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveUser";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "userId": {
          "type": "string",
          "description": "The ID of the user to update, from listUsers or getUser. Leave it out to create a user, with userName and email."
        },
        "userName": {
          "type": "string",
          "description": "The new user name. Leave it out to keep the user name. The site can lock user names in Settings > Security > User Login."
        },
        "email": {
          "type": "string",
          "description": "The new email address. Leave it out to keep the email. The site can lock emails in Settings > Security > User Login."
        },
        "phoneNumber": {
          "type": "string",
          "description": "The new phone number, or an empty text to remove it. Leave it out to keep the phone number. The site can lock phone numbers in Settings > Security > User Login."
        },
        "timeZone": {
          "type": "string",
          "description": "The user's time zone, an IANA ID such as America/New_York, or an empty text to use the site's time zone. Needs the User Time Zone feature."
        },
        "culture": {
          "type": "string",
          "description": "The user's culture, one the site supports such as fr-FR, or an empty text to use the site's culture. Needs the User Localization feature."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates a user (leave userId out and give userName and email), or updates a user's user name, email, phone number, time zone and culture. It never sets a password: a new user sets one with Forgot password, or a person sets it on the Users page. Roles are changed with setUserRoles.";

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

        if (!arguments.TryGetFirstString("userId", out var userId) || string.IsNullOrWhiteSpace(userId))
        {
            return await CreateAsync(services, arguments);
        }

        var (user, error) = await UserToolAccess.FindAsync(services, userId, UsersPermissions.EditUsers);

        if (error is not null)
        {
            return error;
        }

        var hasUserName = arguments.TryGetFirstString("userName", out var userName);
        var hasEmail = arguments.TryGetFirstString("email", out var email);
        var hasPhoneNumber = arguments.TryGetFirstString("phoneNumber", true, out var phoneNumber);
        var hasTimeZone = arguments.TryGetFirstString("timeZone", true, out var timeZone);
        var hasCulture = arguments.TryGetFirstString("culture", true, out var culture);

        userName = userName?.Trim();
        email = email?.Trim();
        phoneNumber = phoneNumber?.Trim();

        // What the call asks to change, compared with what is stored.
        var changesUserName = hasUserName && !string.Equals(userName, user.UserName, StringComparison.Ordinal);
        var changesEmail = hasEmail && !string.Equals(email, user.Email, StringComparison.Ordinal);
        var changesPhoneNumber = hasPhoneNumber && !string.Equals(phoneNumber, user.PhoneNumber ?? string.Empty, StringComparison.Ordinal);

        if (!hasUserName && !hasEmail && !hasPhoneNumber && !hasTimeZone && !hasCulture)
        {
            return "Nothing was saved: give userName, email, phoneNumber, timeZone or culture to change the user.";
        }

        var regional = await ReadRegionalSettingsAsync(services, hasTimeZone, timeZone, hasCulture, culture);

        if (regional.Error is not null)
        {
            return regional.Error;
        }

        var changesTimeZone = hasTimeZone && !string.Equals(regional.TimeZoneId, ReadSection(user, TimeZoneSection, TimeZoneProperty), StringComparison.Ordinal);
        var changesCulture = hasCulture && !string.Equals(regional.Culture, ReadSection(user, LocalizationSection, CultureProperty), StringComparison.Ordinal);

        if (!changesUserName && !changesEmail && !changesPhoneNumber && !changesTimeZone && !changesCulture)
        {
            return "Nothing was saved: the user already has these values.";
        }

        if ((hasUserName && string.IsNullOrEmpty(userName)) || (hasEmail && string.IsNullOrEmpty(email)))
        {
            return "Nothing was saved: the user name and the email of a user cannot be empty.";
        }

        var isOwnAccount = UserToolAccess.IsCaller(caller, user);

        // As on the Edit page, a person changes their own user information only with the permission for it.
        if (isOwnAccount && !await AgentToolAuthorization.IsAuthorizedAsync(services, UsersPermissions.EditOwnUser))
        {
            return "Nothing was saved: you are not allowed to change your own user information.";
        }

        // The Edit page shows a locked field as read-only, to administrators too. A locked field is refused, not skipped.
        var loginSettings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<LoginSettings>();

        if (changesUserName && !loginSettings.AllowChangingUsername)
        {
            return "Nothing was saved: this site does not allow changing a user name. An administrator can allow it in Settings > Security > User Login.";
        }

        if (changesEmail && !loginSettings.AllowChangingEmail)
        {
            return "Nothing was saved: this site does not allow changing an email address. An administrator can allow it in Settings > Security > User Login.";
        }

        if (changesPhoneNumber && !loginSettings.AllowChangingPhoneNumber)
        {
            return "Nothing was saved: this site does not allow changing a phone number. An administrator can allow it in Settings > Security > User Login.";
        }

        if (changesPhoneNumber && !string.IsNullOrEmpty(phoneNumber) && !services.GetRequiredService<IPhoneFormatValidator>().IsValid(phoneNumber))
        {
            return $"Nothing was saved: '{phoneNumber}' is not a valid phone number. Give it in the international format, for example +14155550100.";
        }

        var previous = (user.UserName, user.Email, user.PhoneNumber);
        var previousSections = (user.Properties[TimeZoneSection]?.DeepClone(), user.Properties[LocalizationSection]?.DeepClone());
        var changed = new List<string>();

        if (changesUserName)
        {
            user.UserName = userName;
            changed.Add("userName");
        }

        if (changesEmail)
        {
            user.Email = email;
            changed.Add("email");
        }

        if (changesPhoneNumber)
        {
            user.PhoneNumber = phoneNumber;
            changed.Add("phoneNumber");
        }

        if (changesTimeZone)
        {
            WriteSection(user, TimeZoneSection, TimeZoneProperty, regional.TimeZoneId);
            changed.Add("timeZone");
        }

        if (changesCulture)
        {
            WriteSection(user, LocalizationSection, CultureProperty, regional.Culture);
            changed.Add("culture");
        }

        // The user manager validates the user (a user name or an email that is taken or not valid) and stores it.
        var result = await services.GetRequiredService<UserManager<IUser>>().UpdateAsync(user);

        if (!result.Succeeded)
        {
            // The loaded user is shared with the rest of the request, so the refused values are taken back.
            (user.UserName, user.Email, user.PhoneNumber) = previous;
            Restore(user, TimeZoneSection, previousSections.Item1);
            Restore(user, LocalizationSection, previousSections.Item2);

            return $"Nothing was saved: {string.Join(" ", result.Errors.Select(identityError => identityError.Description))}".TrimEnd();
        }

        string note = null;

        if (isOwnAccount)
        {
            note = await RefreshSignInAsync(services, user)
                ? "Your sign-in was refreshed with the new values."
                : "Sign out and sign in again to see the new values in your own session.";
        }
        else if (changesEmail)
        {
            note = "Whether the email is confirmed did not change. Use setUserAccountState with action confirmEmail only when the new address is known to be verified.";
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            changed,
            user = UserToolProjection.Summarize(user),
            adminUrl = UserToolAccess.GetAdminUrl(services, "Edit", user.UserId),
            note,
        });
    }

    // The sections the user's Regional settings card saves (OrchardCore.Users: UserTimeZone and UserLocalizationSettings),
    // by the names their section drivers store them under. The module's types aren't referenced, so they are read by name.
    internal const string TimeZoneSection = "UserTimeZone";

    internal const string TimeZoneProperty = "TimeZoneId";

    internal const string LocalizationSection = "UserLocalizationSettings";

    internal const string CultureProperty = "Culture";

    internal const string TimeZoneFeatureId = "OrchardCore.Users.TimeZone";

    internal const string LocalizationFeatureId = "OrchardCore.Users.Localization";

    // The value the culture picker posts for "Use site's culture".
    private const string SiteCulture = "none";

    private static async Task<string> CreateAsync(IServiceProvider services, AIFunctionArguments arguments)
    {
        arguments.TryGetFirstString("userName", out var userName);
        arguments.TryGetFirstString("email", out var email);
        arguments.TryGetFirstString("phoneNumber", out var phoneNumber);
        var hasTimeZone = arguments.TryGetFirstString("timeZone", true, out var timeZone);
        var hasCulture = arguments.TryGetFirstString("culture", true, out var culture);

        userName = userName?.Trim();
        email = email?.Trim();
        phoneNumber = phoneNumber?.Trim();

        var user = new User
        {
            UserName = userName,
            Email = email,
        };

        // As the Create page: the permission to edit users, on the new user.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, UsersPermissions.EditUsers, user))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(email))
        {
            return "Nothing was saved: to create a user give userName and email; to change a user give its userId. Use listUsers to find it.";
        }

        if (!string.IsNullOrEmpty(phoneNumber))
        {
            if (!services.GetRequiredService<IPhoneFormatValidator>().IsValid(phoneNumber))
            {
                return $"Nothing was saved: '{phoneNumber}' is not a valid phone number. Give it in the international format, for example +14155550100.";
            }

            user.PhoneNumber = phoneNumber;
        }

        var regional = await ReadRegionalSettingsAsync(services, hasTimeZone, timeZone, hasCulture, culture);

        if (regional.Error is not null)
        {
            return regional.Error;
        }

        if (hasTimeZone)
        {
            WriteSection(user, TimeZoneSection, TimeZoneProperty, regional.TimeZoneId);
        }

        if (hasCulture)
        {
            WriteSection(user, LocalizationSection, CultureProperty, regional.Culture);
        }

        // The user service validates the user name and email (taken, not valid) and creates the user with no password,
        // as it does for a user who signs up with an external login.
        var errors = new List<string>();
        var created = await services.GetRequiredService<IUserService>().CreateUserAsync(user, null, (_, message) => errors.Add(message));

        if (created is null)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}".TrimEnd();
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            created = true,
            user = UserToolProjection.Summarize(user),
            adminUrl = UserToolAccess.GetAdminUrl(services, "Edit", user.UserId),
            note = "The user has no password and no role yet. They set a password with Forgot password on the sign-in page, or a person sets one on the Users page; give roles with setUserRoles. Their email is not confirmed: use setUserAccountState with action confirmEmail only when the address is known to be theirs.",
        });
    }

    // Checks a time zone and a culture as the Regional settings card offers them; an empty value means the site's.
    private static async Task<(string TimeZoneId, string Culture, string Error)> ReadRegionalSettingsAsync(
        IServiceProvider services,
        bool hasTimeZone,
        string timeZone,
        bool hasCulture,
        string culture)
    {
        string timeZoneId = null;
        string cultureName = null;
        var featuresManager = services.GetService<IShellFeaturesManager>();

        if (hasTimeZone)
        {
            if (featuresManager is not null && !await featuresManager.IsFeatureEnabledAsync(TimeZoneFeatureId))
            {
                return (null, null, "Nothing was saved: the User Time Zone feature is off, so users have no time zone of their own.");
            }

            timeZone = timeZone?.Trim();

            if (!string.IsNullOrEmpty(timeZone))
            {
                var zone = (services.GetService<IClock>()?.GetTimeZones() ?? [])
                    .FirstOrDefault(candidate => string.Equals(candidate.TimeZoneId, timeZone, StringComparison.OrdinalIgnoreCase));

                if (zone is null)
                {
                    return (null, null, $"Nothing was saved: '{timeZone}' is not a time zone of this site. Give an IANA ID such as America/New_York; listTimeZones lists them.");
                }

                timeZoneId = zone.TimeZoneId;
            }
        }

        if (hasCulture)
        {
            if (featuresManager is not null && !await featuresManager.IsFeatureEnabledAsync(LocalizationFeatureId))
            {
                return (null, null, "Nothing was saved: the User Localization feature is off, so users have no culture of their own.");
            }

            culture = culture?.Trim();

            if (string.IsNullOrEmpty(culture))
            {
                cultureName = SiteCulture;
            }
            else
            {
                var supported = await (services.GetService<ILocalizationService>()?.GetSupportedCulturesAsync() ?? Task.FromResult<string[]>([CultureInfo.CurrentCulture.Name]));
                var match = supported.FirstOrDefault(candidate => string.Equals(candidate, culture, StringComparison.OrdinalIgnoreCase));

                if (match is null)
                {
                    return (null, null, $"Nothing was saved: '{culture}' is not a culture this site supports. The cultures are: {string.Join(", ", supported)}.");
                }

                cultureName = match;
            }
        }

        return (timeZoneId, cultureName, null);
    }

    private static string ReadSection(User user, string section, string property)
        => user.Properties?[section] is JsonObject values && values[property] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;

    private static void WriteSection(User user, string section, string property, string value)
    {
        if (user.Properties[section] is not JsonObject values)
        {
            values = [];
            user.Properties[section] = values;
        }

        values[property] = value;
    }

    private static void Restore(User user, string section, JsonNode previous)
    {
        if (previous is null)
        {
            user.Properties.Remove(section);
        }
        else
        {
            user.Properties[section] = previous;
        }
    }

    private static async Task<bool> RefreshSignInAsync(IServiceProvider services, User user)
    {
        // The Edit page refreshes the sign-in of a person who changed their own account. A chat answer that is already
        // being streamed cannot set the sign-in cookie any more, so the tool says what to do instead.
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var signInManager = services.GetService<SignInManager<IUser>>();

        if (httpContext is null || httpContext.Response.HasStarted || signInManager is null)
        {
            return false;
        }

        await signInManager.RefreshSignInAsync(user);

        return true;
    }
}
