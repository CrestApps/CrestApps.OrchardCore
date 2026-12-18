using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// The base of the SEO Expert agent's tools: reads the arguments, rejects unknown ones and writes the JSON answers.
/// The tools do not check permissions; who may use them is decided by the AI profile or agent they are attached to.
/// </summary>
internal abstract class SeoAIFunction : AIFunction
{
    /// <summary>
    /// The options of the JSON answers.
    /// </summary>
    protected static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// Gets the names of the arguments the tool takes.
    /// </summary>
    protected abstract IReadOnlyCollection<string> ArgumentNames { get; }

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected sealed override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        if (arguments.Keys.FirstOrDefault(name => !ArgumentNames.Contains(name)) is { } unknown)
        {
            return ArgumentNames.Count == 0
                ? $"'{unknown}' is not an argument of {Name}, which takes none."
                : $"'{unknown}' is not an argument of {Name}. It takes: {string.Join(", ", ArgumentNames)}.";
        }

        return await InvokeAsync(arguments, arguments.Services, cancellationToken);
    }

    /// <summary>
    /// Runs the tool.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    protected abstract ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken);

    /// <summary>
    /// Serializes an answer.
    /// </summary>
    /// <param name="value">The answer.</param>
    /// <returns>The JSON.</returns>
    protected static string ToJson(object value)
        => JsonSerializer.Serialize(value, JsonOptions);

    /// <summary>
    /// Reads a text argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name of the argument.</param>
    /// <returns>The trimmed text, or <see langword="null"/>.</returns>
    protected static string ReadText(AIFunctionArguments arguments, string name)
        => ReadRawText(arguments, name)?.Trim();

    /// <summary>
    /// Reads a text argument without trimming it, for passages of content.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name of the argument.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    protected static string ReadRawText(AIFunctionArguments arguments, string name)
        => arguments.TryGetValue(name, out var value)
            ? value switch
            {
                JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
                JsonElement { ValueKind: JsonValueKind.Number } element => element.GetRawText(),
                JsonElement => null,
                _ => value?.ToString(),
            }
            : null;

    /// <summary>
    /// Reads a Boolean argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name of the argument.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing.</returns>
    protected static bool? ReadBoolean(AIFunctionArguments arguments, string name)
        => arguments.TryGetValue(name, out var value)
            ? value switch
            {
                JsonElement { ValueKind: JsonValueKind.True } => true,
                JsonElement { ValueKind: JsonValueKind.False } => false,
                JsonElement { ValueKind: JsonValueKind.String } element => bool.TryParse(element.GetString(), out var parsed) ? parsed : null,
                bool flag => flag,
                string text => bool.TryParse(text, out var parsed) ? parsed : null,
                _ => null,
            }
            : null;

    /// <summary>
    /// Reads a whole number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name of the argument.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing.</returns>
    protected static int? ReadInteger(AIFunctionArguments arguments, string name)
        => arguments.TryGetValue(name, out var value)
            ? value switch
            {
                JsonElement { ValueKind: JsonValueKind.Number } element when element.TryGetInt32(out var number) => number,
                JsonElement { ValueKind: JsonValueKind.String } element => int.TryParse(element.GetString(), out var parsed) ? parsed : null,
                int number => number,
                long number => (int)Math.Clamp(number, int.MinValue, int.MaxValue),
                string text => int.TryParse(text, out var parsed) ? parsed : null,
                _ => null,
            }
            : null;

    /// <summary>
    /// Reads a list of texts.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name of the argument.</param>
    /// <returns>The texts, or <see langword="null"/> when the argument is missing.</returns>
    protected static IList<string> ReadTexts(AIFunctionArguments arguments, string name)
    {
        if (!arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        IEnumerable<string> items = value switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } element => element.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString())
                .ToList(),
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString()?.Split('\n') ?? [],
            IEnumerable<string> texts => texts,
            string text => text.Split('\n'),
            _ => [],
        };

        return items
            .Select(item => item?.Trim())
            .Where(item => !string.IsNullOrEmpty(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Gets the path of a content item's editor.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="contentItem">The content item.</param>
    /// <returns>The path, or <see langword="null"/>.</returns>
    protected static async Task<string> GetEditorPathAsync(IServiceProvider services, ContentItem contentItem)
    {
        var metadata = await services.GetRequiredService<IContentManager>().PopulateAspectAsync<ContentItemMetadata>(contentItem);
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;

        return metadata.EditorRouteValues is null || httpContext is null
            ? null
            : services.GetRequiredService<LinkGenerator>().GetPathByRouteValues(httpContext, routeName: null, metadata.EditorRouteValues);
    }

    /// <summary>
    /// Says whether a content type has a part.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="partName">The name of the part.</param>
    /// <returns><see langword="true"/> when the type has the part.</returns>
    protected static async Task<bool> HasPartAsync(IServiceProvider services, string contentType, string partName)
    {
        var definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(contentType);

        return definition?.Parts.Any(part => part.Name == partName || part.PartDefinition.Name == partName) == true;
    }

    /// <summary>
    /// Saves a content item as a draft after validating it, leaving the published version as it is.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="contentItem">The draft, loaded with <see cref="VersionOptions.DraftRequired"/>.</param>
    /// <returns>The validation errors, empty when the draft was saved. When there are errors, nothing is saved.</returns>
    protected static async Task<IReadOnlyList<string>> SaveDraftAsync(IServiceProvider services, ContentItem contentItem)
    {
        var contentManager = services.GetRequiredService<IContentManager>();

        await contentManager.UpdateAsync(contentItem);

        var result = await contentManager.ValidateAsync(contentItem);

        if (!result.Succeeded)
        {
            // UpdateAsync, and the DraftRequired load before it, already put the version in the session: cancel it so
            // the scope does not commit a draft the tool reports as not saved.
            await services.GetRequiredService<YSession>().CancelAsync();

            return result.Errors.Select(error => error.ErrorMessage).ToList();
        }

        await contentManager.SaveDraftAsync(contentItem);

        return [];
    }
}
