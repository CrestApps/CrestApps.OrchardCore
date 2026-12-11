using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSql;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.AI;

/// <summary>
/// An agreement AI tool that changes agreements. It acts as the person using the AI: it refuses a caller who is not
/// signed in or who lacks the permission of the Agreements page (<see cref="AgreementsPermissions.ManageAgreements"/>)
/// before it reads an argument, and refuses any argument its schema does not declare. Results are built from an explicit
/// list of fields.
/// </summary>
internal abstract class AgreementsAIToolBase : AIFunction
{
    /// <summary>
    /// The answer to a caller who is not signed in or lacks the permission.
    /// </summary>
    public const string NotAllowedMessage = "You are not allowed to use this function.";

    /// <summary>
    /// The answer when no agreement has the number or id given.
    /// </summary>
    public const string NotFoundMessage = "Nothing was done: no agreement has that number or id. listRecords with the kind agreement lists them, by number, name or account id.";

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private HashSet<string> _argumentNames;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <summary>
    /// Gets the permission the caller needs.
    /// </summary>
    protected virtual Permission Permission => AgreementsPermissions.ManageAgreements;

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = GetCaller(services);
        var authorizationService = services.GetService<IAuthorizationService>();

        if (caller is null || authorizationService is null || !await authorizationService.AuthorizeAsync(caller, Permission))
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
    /// Runs the tool for a signed-in caller who has the permission.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the signed-in caller: the user the chat hubs publish through <see cref="IUserAccessor"/>, or the request's user.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The caller, or <see langword="null"/> when nobody is signed in.</returns>
    protected static ClaimsPrincipal GetCaller(IServiceProvider services)
    {
        var user = services.GetService<IUserAccessor>()?.User;

        if (user?.Identity?.IsAuthenticated != true)
        {
            user = services.GetService<IHttpContextAccessor>()?.HttpContext?.User;
        }

        return user?.Identity?.IsAuthenticated == true
            ? user
            : null;
    }

    /// <summary>
    /// Finds an agreement by its number (such as SA-00042) or its id.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="reference">The number or the id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The agreement, or <see langword="null"/>.</returns>
    protected static async Task<Agreement> FindAgreementAsync(IServiceProvider services, string reference, CancellationToken cancellationToken)
    {
        var text = reference?.Trim();

        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return await services.GetRequiredService<AgreementStore>().FindByNumberAsync(text, cancellationToken)
            ?? await services.GetRequiredService<IAgreementManager>().FindByIdAsync(text, cancellationToken);
    }

    /// <summary>
    /// Writes the changes of the call now, so a change someone else made meanwhile is found before the tool answers.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="null"/> when it was written, or the sentence that says it was not.</returns>
    protected static async Task<string> CommitAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (services.GetService<YesSqlSession>() is not { } session)
        {
            return null;
        }

        try
        {
            await session.SaveChangesAsync(cancellationToken);

            return null;
        }
        catch (ConcurrencyException)
        {
            return "Nothing was saved: someone else changed the agreement at the same moment. Read it again and retry in your next message.";
        }
    }

    /// <summary>
    /// Forgets an agreement the call changed but did not save, so a later call in the same chat message reads it as stored.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="agreement">The agreement.</param>
    protected static void Forget(IServiceProvider services, Agreement agreement)
    {
        if (agreement is not null && services.GetService<YesSqlSession>() is { } session)
        {
            session.Detach(agreement, AgreementsConstants.CollectionName);
        }
    }

    /// <summary>
    /// The fields of an agreement the tools return, the same as the record tools' projection.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>The fields.</returns>
    protected static object Describe(Agreement agreement)
        => AgreementRecordKind.Project(agreement);

    /// <summary>
    /// Writes a result as JSON.
    /// </summary>
    /// <param name="value">The result, built from an explicit list of fields.</param>
    /// <returns>The JSON text.</returns>
    protected static string Json(object value)
        => JsonSerializer.Serialize(value, _jsonOptions);

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    /// <param name="schema">The schema text.</param>
    /// <returns>The schema.</returns>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);

    /// <summary>
    /// Gets whether an argument was given, even empty.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns><see langword="true"/> when the argument was given.</returns>
    protected static bool Has(AIFunctionArguments arguments, string name)
        => arguments is not null && arguments.ContainsKey(name);

    /// <summary>
    /// Reads a text argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The trimmed text, or <see langword="null"/> when it is missing, null or blank.</returns>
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
    /// Reads a number argument, given as a number or as text with a decimal point.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The number, or <see langword="null"/> when it is missing or not a number.</returns>
    protected static decimal? ReadDecimal(AIFunctionArguments arguments, string name)
        => decimal.TryParse(ReadString(arguments, name), NumberStyles.Number & ~NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Reads a whole number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The number, or <see langword="null"/> when it is missing or not a whole number.</returns>
    protected static int? ReadInt(AIFunctionArguments arguments, string name)
        => int.TryParse(ReadString(arguments, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Reads a day written yyyy-MM-dd.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> when the text is a day.</returns>
    protected static bool TryParseDay(string text, out DateOnly day)
        => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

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
