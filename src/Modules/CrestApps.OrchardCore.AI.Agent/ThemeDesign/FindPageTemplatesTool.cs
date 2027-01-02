using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Finds the templates that drew a part of a page, by its text or markup, so the AI knows the one to replace.
/// </summary>
public sealed class FindPageTemplatesTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "findPageTemplates";

    // The matches one call returns.
    private const int PageSize = 10;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "path": {
          "type": "string",
          "description": "The path of a page on this site, such as / for the home page or /blog/my-post. Admin pages start with /Admin."
        },
        "contentItemId": {
          "type": "string",
          "description": "The ID of a content item, to render its page with its latest version, a draft included. Use it instead of path for an item that isn't published: its own path answers 404 until then."
        },
        "text": {
          "type": "string",
          "description": "What to look for on the page: words a visitor reads, such as 'Read more', or a piece of its markup, such as a class name, an id or '<footer'."
        },
        "skip": {
          "type": "integer",
          "minimum": 0,
          "description": "How many matches to leave out, to read on after a call that said more are left."
        }
      },
      "additionalProperties": false,
      "required": ["text"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Finds which templates drew a part of a page, by a text or a piece of markup on it. Each match lists the templates around it, the innermost first (usually the one to replace), with the exact name a template must take to replace it, its source and the more specific names for this content only. Use it when the user points at something on a page, such as a button, a heading or the footer.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetFirstString("text", out var text) || string.IsNullOrWhiteSpace(text))
        {
            return "The text argument is required.";
        }

        var (preview, error) = await RenderPageAsync(services, arguments, cancellationToken);

        if (preview is null)
        {
            return error;
        }

        if (!arguments.TryGetFirst<int>("skip", out var skip) || skip < 0)
        {
            skip = 0;
        }

        var found = ThemePageMarkup.Find(preview.BodyMarkup, text);

        if (found.Count == 0)
        {
            return $"'{text}' is not in the body of {preview.Path}, which answered {preview.StatusCode}. {GetMissingPageHint(preview)} Read the page with previewThemePage, or look for a shorter text. A script can also add it in the browser, where no template draws it.";
        }

        var matches = found.Skip(skip).Take(PageSize).ToArray();
        var used = matches.SelectMany(match => match.Templates).ToHashSet();
        var left = Math.Max(0, found.Count - skip - matches.Length);

        return Serialize(new
        {
            preview.Path,
            preview.StatusCode,
            preview.Profile,
            preview.IsPreview,
            Total = found.Count,
            Left = left,
            Next = left > 0 ? $"Call again with skip {skip + matches.Length} for the rest." : null,
            Matches = matches.Select(match => new { match.Times, TemplatesInnermostFirst = match.Templates, match.Markup }),
            Templates = preview.RenderedTemplates.Where(template => used.Contains(template.Id)).Select(ThemePageMarkup.Describe),
        });
    }
}
