using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Surveys.AI.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// The base of the Surveys AI tools. Their registrations say who may call them.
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
        var user = services is null ? null : AIToolCallerPrincipal.GetSignedIn(services);

        return await InvokeAsync(arguments, services, user, cancellationToken);
    }

    /// <summary>
    /// Runs the tool.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services.</param>
    /// <param name="user">The signed-in caller, or <see langword="null"/> when nobody is signed in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Reads a text argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    protected internal static string Read(AIFunctionArguments arguments, string name)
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

    /// <summary>
    /// Describes a draft the assistant wrote: what was added, where the person reviews it and what is left to fix.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="result">The draft, or the error.</param>
    /// <returns>The answer of the tool.</returns>
    protected static object DescribeDraft(IServiceProvider services, SurveyDraftResult result)
    {
        if (result.Error is not null)
        {
            return result.Error;
        }

        return Json(new
        {
            name = result.Survey.Name,
            title = result.Survey.Title,
            status = result.Survey.Status.ToString(),
            addedPages = result.Pages,
            addedQuestions = result.Questions,
            designer = SitePath(services, $"/{services.GetRequiredService<IOptions<AdminOptions>>().Value.AdminUrlPrefix}/surveys/{result.Survey.ItemId}/design"),
            note = result.InstructionsCut
                ? $"Only the first {SurveyDraftAssistant.MaxInstructionsLength.ToString("N0", CultureInfo.InvariantCulture)} characters of the instructions were used. Add what the rest asks for with {SurveysAIConstants.Tools.AddSurveyPages}."
                : null,
            notAdded = result.NotAdded.Count > 0 ? result.NotAdded : null,
            scoring = result.MadeScored
                ? "The survey was not scored before and is now. The questions it had without points or a right answer were set to 0 points: to score one later, give it points as well as a right answer. Tell the user."
                : null,
            withoutPoints = result.WithoutPoints.Count > 0
                ? $"The survey is scored, and these new questions count 0 points, because they came without points and without a right answer that can be checked: {string.Join(", ", result.WithoutPoints)}. To score one, give it points as well as a right answer. A written answer that a person grades needs points only, and its responses have no result until then. Tell the user."
                : null,
            problems = result.Messages.Select(message => new { error = message.IsError, message = message.Message }),
        });
    }

    // A link the person can open: a tenant's pages are under its prefix, which the request knows. A chat can run without a
    // request, and the tenant's settings know it then.
    private static string SitePath(IServiceProvider services, string path)
    {
        var pathBase = services.GetService<IHttpContextAccessor>()?.HttpContext?.Request.PathBase.Value;

        if (pathBase is null && ShellScope.Context?.Settings?.RequestUrlPrefix is { Length: > 0 } prefix)
        {
            pathBase = "/" + prefix.Trim('/');
        }

        return pathBase + path;
    }
}
