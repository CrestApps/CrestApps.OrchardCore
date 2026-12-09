using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys.Core.Translations;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Saves translated texts of a survey into its draft for one culture, as the survey's Translations page does: the texts
/// of HTML items are sanitized and only the texts given change. The assistant translates them itself, as the Surveys AI
/// Translate page does with the AI model. Needs Manage on the survey, and refuses a draft changed since its texts were
/// read.
/// </summary>
public sealed class SaveSurveyTranslationsTool : SurveysAIToolBase
{
    /// <summary>
    /// The most texts one call saves.
    /// </summary>
    public const int MaxTexts = 500;

    private const int MaxTextLength = 10_000;
    private const string Refused = "Nothing was saved";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name (from listSurveys) or id." },
            "culture": { "type": "string", "description": "The culture the texts are in: one of the site's cultures other than its default one, such as fr-FR." },
            "draftStamp": { "type": "string", "description": "The draftStamp getSurveyTranslations gave (or the one the last save gave back). A draft changed since is not replaced." },
            "translations": { "type": "object", "additionalProperties": { "type": "string" }, "description": "The translated texts, keyed as getSurveyTranslations gives them, such as {\"title:q1\": \"Quel âge avez-vous ?\"}. Keep any HTML tags and {{placeholders}} of the original. An empty text is left out: this tool never removes a translation." },
            "confirm": { "type": "array", "items": { "type": "string" }, "description": "Optional. Keys whose existing translation, unchanged, was checked against the current original and is still right: they stop showing as out of date or to be checked." }
          },
          "required": ["survey", "culture", "draftStamp"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.SaveSurveyTranslations;

    /// <inheritdoc />
    public override string Description => "Saves translated texts of a survey into its draft for one of the site's other cultures, as the Translations page does. Translate the originals from getSurveyTranslations yourself, keep their HTML tags and {{placeholders}}, and key them as getSurveyTranslations gives them, with its draftStamp. Keys the draft doesn't have are left out and listed. Respondents see the translations once the survey is published.";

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
            return await GetSurveyTranslationsTool.CulturesErrorAsync(editor, requested, Refused);
        }

        DateTime? expected = null;

        if (SurveyDraftStampText.TryRead(Read(arguments, "draftStamp"), out var stamp))
        {
            expected = stamp;
        }
        else if (survey.DraftModifiedUtc is not null)
        {
            // Only a draft never saved has no stamp to compare with.
            return $"{Refused}: give the draftStamp {SurveysAIConstants.Tools.GetSurveyTranslations} returned, so a draft changed since is not replaced.";
        }

        var texts = Texts(ReadNode(arguments, "translations"));
        var confirmed = ReadStrings(arguments, "confirm");

        if (texts is null)
        {
            return $"{Refused}: give translations as an object of texts keyed as {SurveysAIConstants.Tools.GetSurveyTranslations} gives them.";
        }

        if (texts.Count + confirmed.Count == 0)
        {
            return $"{Refused}: give at least one translated text, or a key to confirm.";
        }

        if (texts.Count > MaxTexts)
        {
            return $"{Refused}: save at most {MaxTexts} texts at a time.";
        }

        var known = SurveyTextCatalog.KnownKeys(survey.Draft);
        var unknown = texts.Keys.Concat(confirmed).Where(key => !known.Contains(key)).Distinct(StringComparer.Ordinal).ToList();
        var empty = texts.Where(pair => string.IsNullOrWhiteSpace(pair.Value)).Select(pair => pair.Key).ToList();
        var edits = texts
            .Where(pair => known.Contains(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
            .Select(pair => new SurveyTranslationEdit { Key = pair.Key, Translation = pair.Value.Length > MaxTextLength ? pair.Value[..MaxTextLength] : pair.Value })
            .ToList();

        // A key to confirm keeps its current translation: it is posted again unchanged, as the page posts it.
        var current = SurveyTranslations.Texts(survey.Draft, culture);

        foreach (var key in confirmed.Where(key => known.Contains(key) && !texts.ContainsKey(key)))
        {
            if (current.TryGetValue(key, out var translation) && !string.IsNullOrWhiteSpace(translation))
            {
                edits.Add(new SurveyTranslationEdit { Key = key, Translation = translation, Confirmed = true });
            }
        }

        foreach (var edit in edits.Where(edit => confirmed.Contains(edit.Key)))
        {
            edit.Confirmed = true;
        }

        if (edits.Count == 0)
        {
            return $"{Refused}: none of the texts given is a key of the survey's draft with a translation. Read the keys with {SurveysAIConstants.Tools.GetSurveyTranslations}.";
        }

        var (saveError, written) = await editor.SaveAsync(survey, culture, edits, expected, cancellationToken);

        if (saveError == SurveyErrorCode.Busy)
        {
            return $"{Refused}: someone changed the survey's draft since its texts were read. Read them again with {SurveysAIConstants.Tools.GetSurveyTranslations} and try again.";
        }

        if (saveError != SurveyErrorCode.None)
        {
            return $"{Refused}: the survey's draft could not be saved ({saveError}).";
        }

        return Json(new
        {
            survey = survey.Name,
            culture,
            written,
            unknownKeys = unknown.Count > 0 ? unknown : null,
            emptyLeftOut = empty.Count > 0 ? empty : null,
            draftStamp = SurveyDraftStampText.From(survey.DraftModifiedUtc),
            message = "The translations were saved in the draft. Publish the survey to show them to respondents.",
        });
    }

    // The texts by key: an object of texts, or a list of { key, translation }.
    private static Dictionary<string, string> Texts(JsonNode node)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);

        switch (node)
        {
            case JsonObject map:
                foreach (var (key, value) in map)
                {
                    if (!string.IsNullOrWhiteSpace(key))
                    {
                        texts[key.Trim()] = Text(value);
                    }
                }

                return texts;

            case JsonArray list:
                foreach (var item in list.OfType<JsonObject>())
                {
                    var key = Text(item["key"])?.Trim();

                    if (!string.IsNullOrEmpty(key))
                    {
                        texts[key] = Text(item["translation"] ?? item["text"]);
                    }
                }

                return texts;

            default:
                return null;
        }
    }

    private static string Text(JsonNode node)
        => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : node?.ToString();
}
