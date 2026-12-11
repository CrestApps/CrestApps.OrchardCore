using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Translations;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Lists the texts of a survey's draft in one of the site's cultures, as the survey's Translations page shows them: each
/// text's key, original and translation, and whether the translation is missing, out of date or to be checked. Needs
/// Manage on the survey, as the page does.
/// </summary>
public sealed class GetSurveyTranslationsTool : SurveysAIToolBase
{
    /// <summary>
    /// The most texts one call gives back.
    /// </summary>
    public const int MaxTake = 200;

    private const int DefaultTake = 100;
    private const string Refused = "Nothing was read";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name (from listSurveys) or id." },
            "culture": { "type": "string", "description": "One of the site's cultures other than its default one, such as fr-FR. When it is missing or wrong, the cultures are listed." },
            "missingOnly": { "type": "boolean", "default": false, "description": "Optional. Only the texts that have no translation or whose translation is out of date." },
            "skip": { "type": "integer", "minimum": 0, "description": "Optional. How many texts to skip, to read the next ones (see nextSkip)." },
            "take": { "type": "integer", "minimum": 1, "maximum": 200, "description": "Optional. How many texts to read, 100 by default and at most 200." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.GetSurveyTranslations;

    /// <inheritdoc />
    public override string Description => "Lists the texts of a survey's draft in one of the site's other cultures, as the Translations page shows them: each text's key, original and translation, and whether the translation is missing, out of date or to be checked, with the draftStamp saveSurveyTranslations needs. To translate a survey, read its texts here, translate the originals yourself (keep any HTML tags and {{placeholders}}), then save them with saveSurveyTranslations keyed as given here.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // The Translations page's check: Manage on the survey.
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Manage, Refused, cancellationToken);

        if (error is not null)
        {
            return error;
        }

        var editor = services.GetRequiredService<SurveyTranslationEditor>();
        var requested = Read(arguments, "culture");
        var culture = await editor.FindCultureAsync(requested);

        if (culture is null)
        {
            return await CulturesErrorAsync(editor, requested, Refused);
        }

        var sheet = SurveyTranslationEditor.Read(survey, culture);
        var entries = ReadBool(arguments, "missingOnly") == true
            ? sheet.Entries.Where(entry => entry.Missing || entry.Outdated).ToList()
            : sheet.Entries;
        var skip = Math.Max(0, ReadInt(arguments, "skip") ?? 0);
        var take = Math.Clamp(ReadInt(arguments, "take") ?? DefaultTake, 1, MaxTake);
        var page = entries.Skip(skip).Take(take).ToList();

        return Json(new
        {
            survey = survey.Name,
            culture,
            draftStamp = SurveyDraftStampText.From(survey.DraftModifiedUtc),
            texts = sheet.Entries.Count,
            translated = sheet.Translated,
            outdated = sheet.Outdated,
            toCheck = sheet.Unchecked,
            missing = sheet.Entries.Count(entry => entry.Missing),
            matching = entries.Count,
            entries = page.Select(entry => new
            {
                key = entry.Key,
                group = entry.Group,
                label = entry.Label,
                original = entry.Original,
                translation = entry.Translation,
                html = entry.IsHtml ? true : (bool?)null,
                state = entry.Outdated ? "outdated" : entry.Missing ? "missing" : entry.Unchecked ? "toCheck" : "translated",
            }),
            nextSkip = skip + page.Count < entries.Count ? skip + page.Count : (int?)null,
            note = "Translations are saved in the draft: respondents see them once the survey is published.",
        });
    }

    /// <summary>
    /// Says that a culture is missing or not one of the site's, and lists the site's cultures.
    /// </summary>
    /// <param name="editor">The translation editor.</param>
    /// <param name="requested">The culture asked for, or <see langword="null"/>.</param>
    /// <param name="refused">How the refusal starts.</param>
    /// <returns>The sentence.</returns>
    internal static async Task<string> CulturesErrorAsync(SurveyTranslationEditor editor, string requested, string refused)
    {
        var cultures = await editor.ListCulturesAsync();

        if (cultures.Count == 0)
        {
            return $"{refused}: the site has no culture other than its default one to translate into. Add one in the site's localization settings.";
        }

        return requested is null
            ? $"{refused}: say which culture. The site's cultures are: {string.Join(", ", cultures)}."
            : $"{refused}: '{requested}' is not one of the site's cultures. They are: {string.Join(", ", cultures)}.";
    }
}
