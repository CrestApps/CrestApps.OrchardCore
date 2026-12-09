using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.AI;

/// <summary>
/// A Taxation AI tool. It acts as the person using the AI (the user <see cref="AIModuleTools.GetCaller"/> finds), refuses a
/// caller who is not signed in or lacks the permission of the admin page it stands for before it reads an argument, and
/// refuses any argument its schema does not declare. Results are JSON with plain field names; dates are the pure dates
/// the pages show, and times go through <see cref="ILocalClock"/>.
/// </summary>
internal abstract class TaxationAIToolBase : AIFunction
{
    /// <summary>
    /// The answer to a caller who is not signed in or lacks the permission.
    /// </summary>
    public const string NotAllowedMessage = "You are not allowed to use this function.";

    /// <summary>
    /// The longest free text a tool takes, as the admin page's text fields.
    /// </summary>
    protected const int MaxTextLength = 500;

    private HashSet<string> _argumentNames;

    /// <summary>
    /// Gets the permission the caller needs: the one the admin page or action checks. <see langword="null"/> when the
    /// tool checks a permission on the record it changes itself, as a content item's edit permission.
    /// </summary>
    protected abstract Permission Permission { get; }

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected sealed override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var services = arguments.Services;

        if (services is null || AIModuleTools.GetCaller(services) is not { } caller)
        {
            return NotAllowedMessage;
        }

        // A tool whose permission is checked on the record it changes (Permission is null) checks it itself.
        if (Permission is { } permission &&
            (services.GetService<IAuthorizationService>() is not { } authorizationService || !await authorizationService.AuthorizeAsync(caller, permission)))
        {
            return NotAllowedMessage;
        }

        _argumentNames ??= GetArgumentNames(JsonSchema);

        if (arguments.Keys.FirstOrDefault(name => !_argumentNames.Contains(name)) is { } unknown)
        {
            return $"Nothing was done: '{unknown}' is not an argument of {Name}. Use only the arguments the tool declares.";
        }

        return await InvokeAsync(arguments, services, caller, cancellationToken);
    }

    /// <summary>
    /// Runs the tool for a signed-in caller who holds the permission.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken);

    /// <summary>
    /// Runs a change that modules following it (observers, handlers) may fail. When one throws, nothing of the change is
    /// saved, as on the admin page: the session's work is canceled and the error is logged.
    /// </summary>
    /// <typeparam name="T">The change's result.</typeparam>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="what">What was changed, for the log.</param>
    /// <param name="change">The change.</param>
    /// <returns>The result, or the refusal when a module failed.</returns>
    protected static async Task<(T Result, string Failure)> RunAsync<T>(IServiceProvider services, string what, Func<Task<T>> change)
    {
        try
        {
            return (await change(), null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (services.GetService<YesSqlSession>() is { } session)
            {
                await session.CancelAsync();
            }

            services.GetService<ILoggerFactory>()?.CreateLogger<TaxationAIToolBase>()
                .LogError(exception, "A change to {What} from the AI assistant failed, so nothing of it was saved.", what);

            return (default, "Nothing was saved: a module that acts on it failed. The error has been logged.");
        }
    }

    /// <summary>
    /// Gets today in the user's or the site's time zone.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>Today's date.</returns>
    protected static async Task<DateOnly> TodayAsync(IServiceProvider services)
        => DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);

    /// <summary>
    /// Converts a stored UTC time to the user's or the site's time zone.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="utc">The UTC time.</param>
    /// <returns>The local time with its offset, or <see langword="null"/>.</returns>
    protected static Task<string> LocalTimeAsync(IServiceProvider services, DateTime? utc)
        => AIModuleTools.ToLocalAsync(services.GetService<ILocalClock>(), utc);

    /// <summary>
    /// Writes a pure date as it is stored.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>The date as yyyy-MM-dd, or <see langword="null"/>.</returns>
    protected static string Date(DateOnly? date)
        => date is { } value && value != default ? value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

    /// <summary>
    /// Writes a result as JSON.
    /// </summary>
    /// <param name="value">The result, built from an explicit list of fields.</param>
    /// <returns>The JSON text.</returns>
    protected static string Json(object value)
        => AIModuleTools.Json(value);

    /// <summary>
    /// Gets the path of an admin page of the Taxation module.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="controller">The controller.</param>
    /// <param name="action">The action.</param>
    /// <param name="values">The route values.</param>
    /// <returns>The path, or <see langword="null"/> when there is no request to build it from.</returns>
    protected static string AdminPath(IServiceProvider services, string controller, string action, RouteValueDictionary values = null)
        => AIModuleTools.GetAdminPath(services, TaxationConstants.Feature.Taxation, controller, action, values);

    /// <summary>
    /// Reads a text argument, trimmed.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The text, or <see langword="null"/> when it is missing or blank.</returns>
    protected static string Read(AIFunctionArguments arguments, string name)
        => AIModuleTools.ReadString(arguments, name) is { } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    /// <summary>
    /// Reads a yes or no argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or not true or false.</returns>
    protected static bool? ReadBool(AIFunctionArguments arguments, string name)
        => ReadJson(arguments, name) is { } element
            ? element.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String when bool.TryParse(element.GetString(), out var parsed) => parsed,
                _ => null,
            }
            : null;

    /// <summary>
    /// Reads a whole number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <param name="value">The number, or <see langword="null"/> when it is missing.</param>
    /// <returns><see langword="false"/> when it is given but is not a whole number.</returns>
    protected static bool TryReadInt(AIFunctionArguments arguments, string name, out int? value)
    {
        value = null;

        if (ReadJson(arguments, name) is not { } element)
        {
            return true;
        }

        if ((element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number)) ||
            (element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number)))
        {
            value = number;

            return true;
        }

        return false;
    }

    /// <summary>
    /// Reads a decimal number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <param name="value">The number, or <see langword="null"/> when it is missing.</param>
    /// <returns><see langword="false"/> when it is given but is not a number.</returns>
    protected static bool TryReadDecimal(AIFunctionArguments arguments, string name, out decimal? value)
    {
        value = null;

        if (ReadJson(arguments, name) is not { } element)
        {
            return true;
        }

        if ((element.ValueKind == JsonValueKind.Number && element.TryGetDecimal(out var number)) ||
            (element.ValueKind == JsonValueKind.String && decimal.TryParse(element.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out number)))
        {
            value = number;

            return true;
        }

        return false;
    }

    /// <summary>
    /// Reads a date argument written as yyyy-MM-dd.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <param name="value">The date, or <see langword="null"/> when it is missing.</param>
    /// <returns><see langword="false"/> when it is given but is not a date.</returns>
    protected static bool TryReadDate(AIFunctionArguments arguments, string name, out DateOnly? value)
    {
        value = null;

        if (Read(arguments, name) is not { } text)
        {
            return true;
        }

        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            value = date;

            return true;
        }

        return false;
    }

    /// <summary>
    /// Reads an argument as JSON.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or null.</returns>
    protected static JsonElement? ReadJson(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var element = value is JsonElement json ? json : JsonSerializer.SerializeToElement(value);

        return element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : element;
    }

    /// <summary>
    /// Parses a schema written as JSON text.
    /// </summary>
    /// <param name="json">The schema.</param>
    /// <returns>The schema as a JSON element.</returns>
    protected static JsonElement Schema(string json)
        => JsonSerializer.Deserialize<JsonElement>(json);

    private static HashSet<string> GetArgumentNames(JsonElement schema)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        if (schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in properties.EnumerateObject())
            {
                names.Add(property.Name);
            }
        }

        return names;
    }
}
