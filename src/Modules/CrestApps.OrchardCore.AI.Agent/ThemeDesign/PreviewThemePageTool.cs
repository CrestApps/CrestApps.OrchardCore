using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Renders a page of the site as the user sees it, with the profile they preview, so the AI sees what its changes look like.
/// </summary>
public sealed class PreviewThemePageTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "previewThemePage";

    // The characters of markup one call returns, so a long page can't fill the model's context.
    private const int PartLength = 20_000;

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
        "part": {
          "type": "integer",
          "minimum": 1,
          "description": "Which part of a long page's markup to return. 1 by default; the result says how many there are."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Renders a page of the site as the user sees it, with the profile they preview, and returns the name of that profile, its status code, any error, the stylesheets and scripts it loads, every template that rendered it (renderedTemplates), and its body markup without scripts and styles. In the markup, what template 3 drew is between <!--3--> and <!--/3-->, so you see which template drew what: to replace that part, save a template under exactly its name, or under one of its moreSpecificNames for this content only. Parts drawn by code, such as pagers, can be replaced too; modelProperties lists what their Model has. Call it before you choose a template, so you don't have to guess a name. A long page comes in parts. Call it after every change to check that the page works and looks as intended, then fix what is wrong. To see a draft, give its contentItemId instead of a path. For a new theme it also returns stillToDo: what the theme still draws and whether the stylesheet is too small.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var (preview, error) = await RenderPageAsync(services, arguments, cancellationToken);

        if (preview is null)
        {
            return error;
        }

        if (!arguments.TryGetFirst<int>("part", out var part) || part < 1)
        {
            part = 1;
        }

        var parts = ThemePageMarkup.Split(preview.BodyMarkup, PartLength, '<');

        if (part > parts.Count)
        {
            return $"The page has {parts.Count} part(s), so there is no part {part}.";
        }

        var inside = ThemePageMarkup.GetOpen(string.Concat(parts.Take(part - 1)));
        var markup = parts[part - 1];
        var drawn = ThemePageMarkup.GetStarted(markup);

        // The templates no part has a mark of, such as those of the head, go with the first one.
        var marked = part == 1 ? ThemePageMarkup.GetStarted(preview.BodyMarkup) : null;
        var templates = preview.RenderedTemplates
            .Where(template => drawn.Contains(template.Id) || inside.Contains(template.Id) || marked?.Contains(template.Id) == false)
            .Select(ThemePageMarkup.Describe)
            .ToArray();

        var next = part < parts.Count
            ? $"This is part {part} of {parts.Count}. Call again with part {part + 1} for the rest of the markup and its templates, or use findPageTemplates to look for a text on the whole page."
            : null;

        if (part > 1)
        {
            return Serialize(new
            {
                preview.Path,
                preview.StatusCode,
                preview.Profile,
                part,
                parts = parts.Count,
                next,
                templatesOnPage = preview.RenderedTemplates.Count,
                startsInside = inside,
                renderedTemplates = templates,
                bodyMarkup = markup,
            });
        }

        var advice = await GetAdviceAsync(preview, services);
        var isSite = !preview.Path.StartsWith("/Admin", StringComparison.OrdinalIgnoreCase);

        return Serialize(new
        {
            stillToDo = advice.Count == 0 ? null : advice,
            preview.Path,
            preview.StatusCode,
            preview.RedirectedTo,
            preview.Title,
            preview.Error,
            hint = GetMissingPageHint(preview),
            beforeYouReport = isSite && services.GetService<IContentManager>() is not null
                ? $"This is one page. When your changes are done, call {CheckSitePagesTool.TheName} to see a page of every content type."
                : null,
            preview.Profile,
            preview.IsPreview,
            preview.Stylesheets,
            preview.StylesheetSizes,
            preview.Scripts,
            part,
            parts = parts.Count,
            next,
            templatesOnPage = preview.RenderedTemplates.Count,
            renderedTemplates = templates,
            bodyMarkup = markup,
        });
    }

    private static async Task<IReadOnlyList<string>> GetAdviceAsync(ThemePagePreview preview, IServiceProvider services)
    {
        // A new theme is checked against what it set out to do, so the model knows what is left.
        var scope = preview.Path.StartsWith("/Admin", StringComparison.OrdinalIgnoreCase) ? ThemeDesignScope.Admin : ThemeDesignScope.Site;
        var profile = await GetProfileManager(services).GetCurrentAsync();

        if (profile is not null && !(preview.IsPreview && preview.Profile == profile.Name))
        {
            return [$"This is not the profile '{profile.Name}' you work on. Call setThemeDesignPreview to show it to the user, then preview the page again."];
        }

        return await IsNewThemeAsync(services, profile, scope)
            ? ThemeTemplateReview.GetNewThemeAdvice(
                preview.RenderedTemplates.Where(template => !template.IsDrawnByCode).Select(template => (template.Name, template.Source)),
                preview.StylesheetSizes.Where(stylesheet => stylesheet.IsSiteResource).Sum(stylesheet => stylesheet.Bytes ?? 0))
            : [];
    }
}
