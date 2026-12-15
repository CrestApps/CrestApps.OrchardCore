using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Core.AI;

/// <summary>
/// The base of the Learning AI tools of every Learning module. A tool acts as the person using the AI: it refuses anyone
/// who is not signed in, checks the permission of the page it mirrors (on the record, where the page does), and reads
/// only what that person may read. Times come back in the site's or the user's time zone, never in UTC.
/// </summary>
public abstract class LearningToolBase : AIFunction
{
    /// <summary>
    /// The answer to a caller who is not signed in.
    /// </summary>
    public const string SignInRequired = "Nothing was done: this tool works only for a signed-in person.";

    /// <summary>
    /// The options the tools write their results with.
    /// </summary>
    protected static readonly JsonSerializerOptions JsonOptions = JsonSerializerOptions.Web;

    private JsonElement? _schema;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema ??= JsonSerializer.Deserialize<JsonElement>(SchemaText);

    /// <summary>
    /// Gets the JSON schema of the tool's arguments.
    /// </summary>
    protected abstract string SchemaText { get; }

    /// <summary>
    /// Gets whether a visitor who is not signed in may use the tool (a public page's tool, such as the course catalog).
    /// The permission is then checked for the Anonymous role.
    /// </summary>
    protected virtual bool AllowsAnonymous => false;

    /// <summary>
    /// Gets the permission the person must hold to use the tool, or <see langword="null"/> when the tool checks the
    /// permission itself (on a record, or from a scope).
    /// </summary>
    protected abstract Permission Permission { get; }

    /// <summary>
    /// The answer to a caller who lacks a permission.
    /// </summary>
    /// <param name="permission">The permission.</param>
    /// <returns>The text.</returns>
    public static string Denied(Permission permission)
        => $"Nothing was done: the user isn't allowed to do this. It needs the '{permission.Name}' permission.";

    /// <summary>
    /// Gets the signed-in caller of a tool. The chat hubs publish the caller through <see cref="IUserAccessor"/> for the
    /// whole invocation; the request's user is the fallback.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The caller, or <see langword="null"/> when nobody is signed in.</returns>
    public static ClaimsPrincipal GetCaller(IServiceProvider services)
    {
        if (services is null)
        {
            return null;
        }

        var user = services.GetService<IUserAccessor>()?.User
            ?? services.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        return user?.Identity?.IsAuthenticated == true && !string.IsNullOrEmpty(user.FindFirstValue(ClaimTypes.NameIdentifier))
            ? user
            : null;
    }

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var services = arguments.Services;
        var user = GetCaller(services);

        if (user is null && !AllowsAnonymous)
        {
            return SignInRequired;
        }

        // A visitor is checked as the Anonymous role, as the page checks them.
        user ??= new ClaimsPrincipal(new ClaimsIdentity());

        if (Permission is not null && !await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, Permission))
        {
            return Denied(Permission);
        }

        return await InvokeAsync(arguments, services, user, cancellationToken);
    }

    /// <summary>
    /// Runs the tool for a signed-in person who holds its permission.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="user">The person using the AI.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the id of the person using the AI.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The user id.</returns>
    protected static string UserIdOf(ClaimsPrincipal user)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>
    /// Whether the person holds the permission, on the record when one is given.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The person.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="resource">The record, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the person holds it.</returns>
    protected static Task<bool> IsAllowedAsync(IServiceProvider services, ClaimsPrincipal user, Permission permission, object resource = null)
        => services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, permission, resource);

    /// <summary>
    /// Reads a text argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The trimmed value, or <see langword="null"/>.</returns>
    protected static string Read(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var text = value is JsonElement element
            ? element.ValueKind switch
            {
                JsonValueKind.String => element.GetString(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                _ => element.ToString(),
            }
            : Convert.ToString(value, CultureInfo.InvariantCulture);

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// Reads a whole number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    protected static int? ReadInt(AIFunctionArguments arguments, string name)
        => int.TryParse(Read(arguments, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Reads a number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    protected static decimal? ReadDecimal(AIFunctionArguments arguments, string name)
        => decimal.TryParse(Read(arguments, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Reads a yes or no argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/> when it is not given.</returns>
    protected static bool? ReadBool(AIFunctionArguments arguments, string name)
        => bool.TryParse(Read(arguments, name), out var value) ? value : null;

    /// <summary>
    /// Reads a list of texts: a JSON array, or one text with commas.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The trimmed values, or <see langword="null"/> when the argument is not given.</returns>
    protected static IReadOnlyList<string> ReadList(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        IEnumerable<string> items = value switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } array => array.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : item.ToString()),
            JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
            JsonElement element => (element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString()).Split(','),
            string text => text.Split(','),
            IEnumerable<string> texts => texts,
            System.Collections.IEnumerable objects => objects.Cast<object>().Select(item => Convert.ToString(item, CultureInfo.InvariantCulture)),
            _ => [Convert.ToString(value, CultureInfo.InvariantCulture)],
        };

        return items?
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Reads an argument that holds a JSON array of objects.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The objects, or <see langword="null"/> when the argument is not given.</returns>
    protected static IReadOnlyList<JsonElement> ReadObjects(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var element = value is JsonElement json ? json : JsonSerializer.SerializeToElement(value, JsonOptions);

        if (element.ValueKind == JsonValueKind.String && element.GetString() is { } text && text.TrimStart().StartsWith('['))
        {
            element = JsonSerializer.Deserialize<JsonElement>(text);
        }

        return element.ValueKind == JsonValueKind.Array
            ? element.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object).ToArray()
            : null;
    }

    /// <summary>
    /// Reads a text property of a JSON object.
    /// </summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The property's name.</param>
    /// <returns>The trimmed text, or <see langword="null"/>.</returns>
    protected static string Text(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => value.ToString(),
        };

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// Reads a local date and time argument ("yyyy-MM-dd" or "yyyy-MM-ddTHH:mm" in the user's time zone) and turns it
    /// into UTC the way the admin pages do.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>Whether the argument is given, whether it is a date, and its UTC value.</returns>
    protected static async Task<(bool Given, bool Valid, DateTime? Utc)> ReadLocalTimeAsync(IServiceProvider services, AIFunctionArguments arguments, string name)
    {
        var text = Read(arguments, name);

        if (text is null)
        {
            return (false, true, null);
        }

        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return (true, false, null);
        }

        // A day alone ends that day: access to the end of the 31st, as the date pickers on the pages mean it.
        if (text.Length <= 10)
        {
            local = local.Date.AddDays(1).AddMinutes(-1);
        }

        return (true, true, await ToUtcAsync(services, local));
    }

    /// <summary>
    /// Turns a time in the user's time zone into UTC, as the admin pages do.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="local">The local time.</param>
    /// <returns>The UTC time.</returns>
    protected static async Task<DateTime> ToUtcAsync(IServiceProvider services, DateTime local)
        => await services.GetRequiredService<ILocalClock>().ToUtcLenientAsync(DateTime.SpecifyKind(local, DateTimeKind.Unspecified));

    /// <summary>
    /// Writes a UTC time in the user's time zone as "yyyy-MM-dd HH:mm".
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="utc">The UTC time.</param>
    /// <returns>The local time, or <see langword="null"/>.</returns>
    protected static Task<string> LocalAsync(IServiceProvider services, DateTime? utc)
        => LearningLocalTime.FormatAsync(services.GetRequiredService<ILocalClock>(), utc);

    /// <summary>
    /// Gets the id of the time zone the tool's times are written in.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The time zone id.</returns>
    protected static Task<string> TimeZoneAsync(IServiceProvider services)
        => LearningLocalTime.TimeZoneAsync(services.GetRequiredService<ILocalClock>());

    /// <summary>
    /// Finds one person by user id, user name or e-mail address, or the caller when the person is "me".
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The signed-in caller.</param>
    /// <param name="person">The user id, user name or e-mail address, or "me".</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The person, or <see langword="null"/> when no one or more than one matches.</returns>
    protected static Task<UserSearchResult> FindPersonAsync(IServiceProvider services, ClaimsPrincipal user, string person, CancellationToken cancellationToken)
        => FindPersonAsync(services, string.Equals(person?.Trim(), "me", StringComparison.OrdinalIgnoreCase) ? UserIdOf(user) : person, cancellationToken);

    /// <summary>
    /// Finds one person by user id, user name or e-mail address.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="person">The user id, user name or e-mail address.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The person, or <see langword="null"/> when no one or more than one matches.</returns>
    protected static async Task<UserSearchResult> FindPersonAsync(IServiceProvider services, string person, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(person))
        {
            return null;
        }

        var users = services.GetRequiredService<IUserSearchService>();
        var text = person.Trim();
        var byId = await users.GetAsync([text], cancellationToken);

        if (byId.FirstOrDefault(user => user.UserId == text) is { } found)
        {
            return found;
        }

        var matches = (await users.SearchAsync(new UserSearchQuery { Text = text, MatchEmail = true, MaxResults = 10 }, cancellationToken))
            .Where(user => string.Equals(user.UserName, text, StringComparison.OrdinalIgnoreCase) || string.Equals(user.Email, text, StringComparison.OrdinalIgnoreCase))
            .GroupBy(user => user.UserId, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();

        return matches.Length == 1 ? matches[0] : null;
    }

    /// <summary>
    /// Gets the names to show for people.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="userIds">The user ids.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The name of each id; an unknown id names itself.</returns>
    protected static async Task<IDictionary<string, string>> NamesAsync(IServiceProvider services, IEnumerable<string> userIds, CancellationToken cancellationToken)
    {
        var ids = (userIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();
        var names = ids.ToDictionary(id => id, id => id, StringComparer.Ordinal);

        if (ids.Length == 0)
        {
            return names;
        }

        foreach (var user in await services.GetRequiredService<IUserSearchService>().GetAsync(ids, cancellationToken))
        {
            names[user.UserId] = string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName : user.DisplayName;
        }

        return names;
    }

    /// <summary>
    /// Gets the path base of the tenant ("/tenant" or empty), from the request or, in a chat without one, from the
    /// tenant's URL prefix.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The path base.</returns>
    protected static string PathBase(IServiceProvider services)
    {
        if (services.GetService<IHttpContextAccessor>()?.HttpContext?.Request.PathBase.Value is { Length: > 0 } pathBase)
        {
            return pathBase;
        }

        var prefix = services.GetService<ShellSettings>()?.RequestUrlPrefix;

        return string.IsNullOrEmpty(prefix) ? string.Empty : "/" + prefix;
    }

    /// <summary>
    /// Gets the public link of a content item (a course's page), or <see langword="null"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="contentItem">The content item.</param>
    /// <returns>The link.</returns>
    protected static async Task<string> DisplayUrlAsync(IServiceProvider services, ContentItem contentItem)
    {
        if (contentItem is null || services.GetService<LinkGenerator>() is not { } links)
        {
            return null;
        }

        var metadata = await services.GetRequiredService<IContentManager>().PopulateAspectAsync<ContentItemMetadata>(contentItem);

        if (metadata?.DisplayRouteValues is null)
        {
            return null;
        }

        return links.GetPathByRouteValues(routeName: null, metadata.DisplayRouteValues, new PathString(PathBase(services)));
    }

    /// <summary>
    /// Writes a result as JSON.
    /// </summary>
    /// <param name="value">The result.</param>
    /// <returns>The JSON.</returns>
    protected static string Json(object value)
        => JsonSerializer.Serialize(value, JsonOptions);
}
