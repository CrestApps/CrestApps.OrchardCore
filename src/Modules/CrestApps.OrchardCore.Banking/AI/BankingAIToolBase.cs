using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.AI;

/// <summary>
/// A Banking AI tool: it runs for the signed-in person (the chat's user, or the request's user when there is no chat
/// user), refuses an argument it does not declare, and checks the permission of the page it mirrors before it reads or
/// changes anything. A tool never returns a full account or routing number, a check line (MICR) or a tax id, and never
/// takes a typed account number: payments go by check or to a saved bank account chosen by its id.
/// </summary>
internal abstract class BankingAIToolBase : AIFunction
{
    /// <summary>
    /// The answer to a caller who is not signed in or lacks the permission.
    /// </summary>
    public const string NotAllowedMessage = "You are not allowed to use this function.";

    /// <summary>
    /// How many rows a list returns when the call does not say.
    /// </summary>
    protected const int DefaultPageSize = 20;

    /// <summary>
    /// The most rows a list returns.
    /// </summary>
    protected const int MaxPageSize = 50;

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private HashSet<string> _argumentNames;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <summary>
    /// Gets the permission the caller needs, the one the page checks.
    /// </summary>
    protected abstract Permission Permission { get; }

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = GetCaller(services);

        if (caller is null || !await IsAuthorizedAsync(services, caller, Permission))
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
    /// Runs the tool for a signed-in caller who has <see cref="Permission"/>.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the call.</param>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answer.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the signed-in caller: the chat's user first, then the request's user.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <returns>The caller, or <see langword="null"/> when nobody is signed in.</returns>
    protected static ClaimsPrincipal GetCaller(IServiceProvider services)
    {
        var user = services.GetService<IUserAccessor>()?.User;

        if (user?.Identity?.IsAuthenticated != true)
        {
            user = services.GetService<IHttpContextAccessor>()?.HttpContext?.User;
        }

        return user?.Identity?.IsAuthenticated == true ? user : null;
    }

    /// <summary>
    /// Checks a permission of the caller.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="permission">The permission.</param>
    /// <returns><see langword="true"/> when the caller has it.</returns>
    protected static async Task<bool> IsAuthorizedAsync(IServiceProvider services, ClaimsPrincipal caller, Permission permission)
        => services.GetService<IAuthorizationService>() is { } authorization && await authorization.AuthorizeAsync(caller, permission);

    /// <summary>
    /// Writes an answer as JSON.
    /// </summary>
    /// <param name="value">The answer.</param>
    /// <returns>The JSON.</returns>
    protected static string Json(object value)
        => JsonSerializer.Serialize(value, _jsonOptions);

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    /// <param name="schema">The schema.</param>
    /// <returns>The schema element.</returns>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);

    /// <summary>
    /// Reads a text argument, trimmed; <see langword="null"/> when it is missing or blank.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The text.</returns>
    protected static string ReadString(AIFunctionArguments arguments, string name)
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
    /// Reads a list of texts, from a JSON array or one text.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The distinct texts, in order.</returns>
    protected static IReadOnlyList<string> ReadStrings(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return [];
        }

        IEnumerable<string> values = value switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } array => array.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : item.ToString()),
            JsonElement element => [element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString()],
            string text => [text],
            IEnumerable<string> texts => texts,
            System.Collections.IEnumerable items => items.Cast<object>().Select(item => Convert.ToString(item, CultureInfo.InvariantCulture)),
            _ => [Convert.ToString(value, CultureInfo.InvariantCulture)],
        };

        return [.. values.Where(text => !string.IsNullOrWhiteSpace(text)).Select(text => text.Trim()).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Reads a number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <param name="value">The number.</param>
    /// <returns><see langword="true"/> when the argument is missing or a number; <see langword="false"/> when it is not a number.</returns>
    protected static bool TryReadDecimal(AIFunctionArguments arguments, string name, out decimal? value)
    {
        value = null;

        if (ReadString(arguments, name) is not { } text)
        {
            return true;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
        {
            value = number;

            return true;
        }

        return false;
    }

    /// <summary>
    /// Reads a whole number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The number, or <see langword="null"/> when it is missing or not a whole number.</returns>
    protected static long? ReadLong(AIFunctionArguments arguments, string name)
        => long.TryParse(ReadString(arguments, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Reads a yes or no argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing.</returns>
    protected static bool? ReadBool(AIFunctionArguments arguments, string name)
        => bool.TryParse(ReadString(arguments, name), out var value) ? value : null;

    /// <summary>
    /// Reads a day given as yyyy-MM-dd.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> when the argument is missing or a day; <see langword="false"/> when it is not a day.</returns>
    protected static bool TryReadDay(AIFunctionArguments arguments, string name, out DateOnly? day)
    {
        day = null;

        if (ReadString(arguments, name) is not { } text)
        {
            return true;
        }

        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
        {
            day = value;

            return true;
        }

        return false;
    }

    /// <summary>
    /// Reads the page and page size of a list.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The page, from 1, and its size.</returns>
    protected static (int Page, int PageSize) ReadPaging(AIFunctionArguments arguments)
    {
        var page = ReadLong(arguments, "page");
        var pageSize = ReadLong(arguments, "pageSize");

        return ((int)Math.Clamp(page ?? 1, 1, int.MaxValue), (int)Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize));
    }

    /// <summary>
    /// Writes a day as yyyy-MM-dd.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    protected static string Day(DateOnly? day)
        => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes a stored UTC time in the site's or user's time zone, as yyyy-MM-dd HH:mm.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="utc">The UTC time.</param>
    /// <returns>The local time, or <see langword="null"/>.</returns>
    internal static async Task<string> LocalAsync(IServiceProvider services, DateTime? utc)
    {
        if (utc is not { } value || value == default)
        {
            return null;
        }

        var local = await services.GetRequiredService<ILocalClock>().ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));

        return local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Gets today in the site's or user's time zone.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <returns>Today.</returns>
    internal static async Task<DateOnly> TodayAsync(IServiceProvider services)
        => DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);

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
