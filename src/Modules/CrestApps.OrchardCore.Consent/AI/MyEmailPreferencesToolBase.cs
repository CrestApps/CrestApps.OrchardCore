using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Consent.AI;

/// <summary>
/// A self-service e-mail preferences tool. It acts only for the signed-in person and only on their own account's e-mail
/// address, and only once the account has confirmed it (<see cref="AccountEmails"/>, the proof the sign-up widget uses):
/// it never takes an address, so nobody can read or change another person's preferences through it.
/// </summary>
internal abstract class MyEmailPreferencesToolBase : AIFunction
{
    /// <summary>
    /// The answer to a caller who is not signed in.
    /// </summary>
    public const string NotSignedInMessage = "Nothing was done: sign in to see or change your e-mail preferences. Anyone else uses the link at the bottom of any marketing e-mail.";

    /// <summary>
    /// The answer to a caller whose account has no confirmed e-mail address.
    /// </summary>
    public const string UnconfirmedMessage = "Nothing was done: your account's e-mail address is not confirmed, so it can't prove the address is yours. Confirm it from your account, or use the link at the bottom of any marketing e-mail.";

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

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (GetCaller(services) is not { } caller)
        {
            return NotSignedInMessage;
        }

        _argumentNames ??= GetArgumentNames(JsonSchema);

        if (arguments.Keys.FirstOrDefault(name => !_argumentNames.Contains(name)) is { } unknown)
        {
            return $"Nothing was done: '{unknown}' is not an argument of {Name}. It works only on your own account's e-mail address and takes no address.";
        }

        if (await AccountEmails.GetConfirmedAsync(services, caller) is not { } address)
        {
            return UnconfirmedMessage;
        }

        return await InvokeAsync(arguments, services, caller, address, cancellationToken);
    }

    /// <summary>
    /// Runs the tool for the signed-in person, on their confirmed account e-mail.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="address">Their confirmed account e-mail, normalized.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, string address, CancellationToken cancellationToken);

    /// <summary>
    /// Returns whether the address stopped all marketing e-mail.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="address">The normalized address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when marketing e-mail to the address is stopped.</returns>
    protected static async Task<bool> MarketingStoppedAsync(IServiceProvider services, string address, CancellationToken cancellationToken)
    {
        var status = await services.GetRequiredService<IConsentService>().GetAsync(new ConsentQuery
        {
            Channel = ConsentChannels.Email,
            Address = address,
            Purpose = ConsentPurposes.Marketing,
        }, cancellationToken);

        return status.HasOptedOut;
    }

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

    // The user the chat hubs publish through IUserAccessor, or the request's user.
    private static ClaimsPrincipal GetCaller(IServiceProvider services)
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
