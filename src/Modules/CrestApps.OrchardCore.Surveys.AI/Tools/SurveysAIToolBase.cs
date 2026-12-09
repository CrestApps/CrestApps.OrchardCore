using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// The base of the Surveys AI tools: they work only for a signed-in person, and each checks that person's access to
/// every survey it reads or writes.
/// </summary>
public abstract class SurveysAIToolBase : AIFunction
{
    /// <summary>
    /// The options results are serialized with.
    /// </summary>
    protected static readonly JsonSerializerOptions JsonOptions = JsonSerializerOptions.Web;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var services = arguments.Services;
        var user = services?.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(SurveyUserIds.Of(user)))
        {
            return "This tool works only for a signed-in person.";
        }

        return await InvokeAsync(arguments, services, user, cancellationToken);
    }

    /// <summary>
    /// Runs the tool for a signed-in person.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services.</param>
    /// <param name="user">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Reads a text argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    protected static string Read(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var text = value is JsonElement element
            ? element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString()
            : Convert.ToString(value, CultureInfo.InvariantCulture);

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// Reads a yes or no argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or not a yes or no.</returns>
    protected static bool? ReadBool(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        return value switch
        {
            bool flag => flag,
            JsonElement { ValueKind: JsonValueKind.True } => true,
            JsonElement { ValueKind: JsonValueKind.False } => false,
            JsonElement { ValueKind: JsonValueKind.String } element => bool.TryParse(element.GetString(), out var parsed) ? parsed : null,
            string text => bool.TryParse(text, out var parsed) ? parsed : null,
            _ => null,
        };
    }

    /// <summary>
    /// Reads a whole number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns>The number, or <see langword="null"/> when it is missing or not a whole number.</returns>
    protected static int? ReadInt(AIFunctionArguments arguments, string name)
        => int.TryParse(Read(arguments, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>
    /// Reads a number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns>The number, or <see langword="null"/> when it is missing or not a number.</returns>
    protected static decimal? ReadDecimal(AIFunctionArguments arguments, string name)
        => decimal.TryParse(Read(arguments, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>
    /// Reads a list of texts: a JSON array of strings, or one text with the values separated by commas.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns>The texts, trimmed, without empty ones or repeats; empty when the argument is missing.</returns>
    protected static List<string> ReadStrings(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return [];
        }

        IEnumerable<string> items = value switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } array => array.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : item.ToString()),
            JsonElement { ValueKind: JsonValueKind.String } element => (element.GetString() ?? string.Empty).Split(','),
            JsonArray array => array.Select(item => item?.ToString()),
            IEnumerable<string> strings => strings,
            string text => text.Split(','),
            _ => [Convert.ToString(value, CultureInfo.InvariantCulture)],
        };

        return items
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Reads an argument as a JSON node, such as an object or an array the model sent.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns>The node, or <see langword="null"/> when it is missing or not JSON.</returns>
    protected static JsonNode ReadNode(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        try
        {
            return value switch
            {
                JsonNode node => node,
                JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
                JsonElement { ValueKind: JsonValueKind.String } element => JsonNode.Parse(element.GetString() ?? "null"),
                JsonElement element => JsonNode.Parse(element.GetRawText()),
                string text => JsonNode.Parse(text),
                _ => JsonSerializer.SerializeToNode(value),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds a survey by its id or its technical name.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="reference">The id or technical name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey, or <see langword="null"/>.</returns>
    protected static async Task<Survey> FindSurveyAsync(IServiceProvider services, string reference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        var surveys = services.GetRequiredService<ISurveyManager>();

        return await surveys.FindByIdAsync(reference.Trim(), cancellationToken)
            ?? await surveys.FindByNameAsync(reference.Trim(), cancellationToken);
    }

    /// <summary>
    /// Finds a survey by its id or technical name and checks that the user may do an operation on it, as its admin page
    /// checks.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The user.</param>
    /// <param name="reference">The id or technical name.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="refused">How a refusal starts, such as "Nothing was published".</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey, or the sentence that says why the tool can't go on.</returns>
    protected static async Task<(Survey Survey, string Error)> AuthorizeSurveyAsync(
        IServiceProvider services,
        ClaimsPrincipal user,
        string reference,
        SurveyOperation operation,
        string refused,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return (null, $"{refused}: say which survey, by its technical name or id (find it with {SurveysAIConstants.Tools.ListSurveys}).");
        }

        var survey = await FindSurveyAsync(services, reference, cancellationToken);

        if (survey is null)
        {
            return (null, $"{refused}: there is no survey '{reference.Trim()}'. Find it with {SurveysAIConstants.Tools.ListSurveys}.");
        }

        if (!await services.GetRequiredService<ISurveyAuthorizationService>().AuthorizeAsync(user, survey, operation, cancellationToken))
        {
            return (null, $"{refused}: the user isn't allowed to do this on the survey '{survey.Name}'.");
        }

        return (survey, null);
    }

    /// <summary>
    /// Writes a UTC time in the caller's or the site's time zone, never in UTC.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="utc">The UTC time, or <see langword="null"/>.</param>
    /// <returns>The local time with its offset, or <see langword="null"/>.</returns>
    protected static async Task<string> LocalTimeAsync(IServiceProvider services, DateTime? utc)
    {
        if (utc is null || utc.Value == default || services.GetService<ILocalClock>() is not { } localClock)
        {
            return null;
        }

        var local = await localClock.ConvertToLocalAsync(DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc));

        return local.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Builds the app-relative address of an admin page, such as <c>~/Admin/surveys/abc/design</c>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="path">The path under the admin prefix, without a leading slash.</param>
    /// <returns>The address.</returns>
    protected static string AdminPath(IServiceProvider services, string path)
        => $"~/{services.GetService<IOptions<AdminOptions>>()?.Value.AdminUrlPrefix ?? "Admin"}/{path}";

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    /// <param name="schema">The schema.</param>
    /// <returns>The schema element.</returns>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);

    /// <summary>
    /// Serializes a result.
    /// </summary>
    /// <param name="value">The result.</param>
    /// <returns>The JSON.</returns>
    protected static string Json(object value)
        => JsonSerializer.Serialize(value, JsonOptions);
}
