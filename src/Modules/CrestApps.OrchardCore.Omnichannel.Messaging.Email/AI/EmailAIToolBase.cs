using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.AI;

/// <summary>
/// An e-mail address and suppression AI tool: it acts as the person using the AI, so it refuses a caller who is not
/// signed in or lacks Manage channel endpoints, the permission the addresses and suppression pages check.
/// </summary>
internal abstract class EmailAIToolBase : AIFunction
{
    /// <summary>
    /// The answer to a caller who is not signed in or lacks the permission.
    /// </summary>
    public const string NotAllowedMessage = "You are not allowed to use this function.";

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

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

        var user = arguments.Services.GetService<IUserAccessor>()?.User
            ?? arguments.Services.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated != true)
        {
            return NotAllowedMessage;
        }

        var authorizationService = arguments.Services.GetService<IAuthorizationService>();

        if (authorizationService is null || !await authorizationService.AuthorizeAsync(user, OmnichannelConstants.Permissions.ManageChannelEndpoints))
        {
            return NotAllowedMessage;
        }

        return await InvokeAsync(arguments, arguments.Services, user, cancellationToken);
    }

    /// <summary>
    /// Runs the tool for a signed-in caller who may manage the business's addresses.
    /// </summary>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Finds one of the business's e-mail addresses by id, or by the address itself.
    /// </summary>
    /// <returns>The address, or <see langword="null"/> when it is not an e-mail address of the business.</returns>
    protected static async Task<OmnichannelChannelEndpoint> FindEmailAddressAsync(IServiceProvider services, string idOrAddress, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idOrAddress))
        {
            return null;
        }

        var manager = services.GetRequiredService<IOmnichannelChannelEndpointManager>();
        var endpoint = await manager.FindByIdAsync(idOrAddress, cancellationToken)
            ?? await manager.GetByServiceAddressAsync(EmailChannelConstants.ChannelName, idOrAddress.Trim(), cancellationToken);

        return endpoint is not null && string.Equals(endpoint.GetAddressType(), OmnichannelAddressTypes.EmailAddress, StringComparison.OrdinalIgnoreCase)
            ? endpoint
            : null;
    }

    /// <summary>
    /// The refusal when no e-mail address matches.
    /// </summary>
    protected static string AddressNotFound(string what, string idOrAddress)
        => $"Nothing was {what}: '{idOrAddress}' is not one of the business's e-mail addresses. Use listRecords with the kind omnichannelAddress to find it.";

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);

    /// <summary>
    /// Writes a result as JSON.
    /// </summary>
    internal static string Json(object value)
        => JsonSerializer.Serialize(value, _jsonOptions);

    /// <summary>
    /// Reads a text argument; <see langword="null"/> when missing or blank.
    /// </summary>
    protected static string ReadString(AIFunctionArguments arguments, string key)
        => arguments.TryGetValue(key, out var value) && ToNode(value) is JsonValue text && text.TryGetValue<string>(out var result) && !string.IsNullOrWhiteSpace(result)
            ? result.Trim()
            : null;

    /// <summary>
    /// Reads a list of texts; a single text counts as one.
    /// </summary>
    protected static List<string> ReadStrings(AIFunctionArguments arguments, string key)
    {
        if (!arguments.TryGetValue(key, out var value) || ToNode(value) is not { } node)
        {
            return [];
        }

        IEnumerable<string> values = node is JsonArray array
            ? array.Select(item => item is JsonValue text && text.TryGetValue<string>(out var one) ? one : null)
            : node is JsonValue single && single.TryGetValue<string>(out var only) ? [only] : [];

        return values
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .Select(text => text.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Reads the arguments as a JSON object.
    /// </summary>
    protected static JsonObject ReadObject(AIFunctionArguments arguments)
    {
        var json = new JsonObject();

        foreach (var (key, value) in arguments)
        {
            json[key] = ToNode(value);
        }

        return json;
    }

    /// <summary>
    /// Converts a stored UTC time to the user's or the site's time zone.
    /// </summary>
    internal static async Task<string> ToLocalAsync(ILocalClock localClock, DateTime? utc)
    {
        if (utc is null || utc.Value == default || localClock is null)
        {
            return null;
        }

        var local = await localClock.ConvertToLocalAsync(DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc));

        return local.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
    }

    private static JsonNode ToNode(object value)
        => value switch
        {
            null => null,
            JsonNode node => node.DeepClone(),
            JsonElement element => JsonNode.Parse(element.GetRawText()),
            _ => JsonSerializer.SerializeToNode(value),
        };
}
