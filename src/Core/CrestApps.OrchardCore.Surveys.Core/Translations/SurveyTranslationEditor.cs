using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Core.Translations;

/// <summary>
/// The work of a survey's Translations page: the site's cultures a draft can be translated into, the texts of the draft
/// in one culture (original, translation, out of date or to be checked), and saving translated texts into the draft.
/// Translations are part of the definition: respondents see them once the draft is published. The page and the AI
/// translation tools share it.
/// </summary>
public sealed class SurveyTranslationEditor
{
    private readonly ISurveyManager _manager;
    private readonly ILocalizationService _localizationService;
    private readonly IHtmlSanitizerService _htmlSanitizer;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyTranslationEditor"/> class.
    /// </summary>
    /// <param name="manager">The survey manager.</param>
    /// <param name="localizationService">The localization service, for the site's cultures.</param>
    /// <param name="htmlSanitizer">The HTML sanitizer.</param>
    public SurveyTranslationEditor(ISurveyManager manager, ILocalizationService localizationService, IHtmlSanitizerService htmlSanitizer)
    {
        _manager = manager;
        _localizationService = localizationService;
        _htmlSanitizer = htmlSanitizer;
    }

    /// <summary>
    /// Lists the cultures a survey can be translated into: every culture the site supports but its default one.
    /// </summary>
    /// <returns>The culture names.</returns>
    public async Task<IReadOnlyList<string>> ListCulturesAsync()
    {
        var supported = await _localizationService.GetSupportedCulturesAsync();
        var defaultCulture = await _localizationService.GetDefaultCultureAsync();

        return (supported ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name) && !string.Equals(name, defaultCulture, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// Finds one of the cultures a survey can be translated into.
    /// </summary>
    /// <param name="culture">The culture, in any case.</param>
    /// <returns>The culture's name as the site has it, or <see langword="null"/>.</returns>
    public async Task<string> FindCultureAsync(string culture)
        => string.IsNullOrWhiteSpace(culture)
            ? null
            : (await ListCulturesAsync()).FirstOrDefault(item => string.Equals(item, culture.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Reads the texts of a survey's draft in a culture, in the order of the draft.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="culture">The culture.</param>
    /// <returns>The texts.</returns>
    public static SurveyTranslationSheet Read(Survey survey, string culture)
    {
        ArgumentNullException.ThrowIfNull(survey);

        var texts = SurveyTranslations.Texts(survey.Draft, culture);
        var outdated = SurveyTranslations.OutdatedKeys(survey.Draft, culture);
        var toCheck = SurveyTranslations.UncheckedKeys(survey.Draft, culture);
        var sheet = new SurveyTranslationSheet
        {
            Culture = culture,
            DraftModifiedUtc = survey.DraftModifiedUtc,
        };

        foreach (var entry in SurveyTextCatalog.Describe(survey.Draft))
        {
            var translation = texts.TryGetValue(entry.Key, out var text) ? text : null;

            sheet.Entries.Add(new SurveyTranslationSheetEntry
            {
                Key = entry.Key,
                Group = entry.Group,
                Label = entry.Label,
                Original = entry.Text,
                Translation = translation,
                IsHtml = entry.IsHtml,
                Outdated = outdated.Contains(entry.Key),
                Unchecked = toCheck.Contains(entry.Key),
            });

            if (outdated.Contains(entry.Key))
            {
                sheet.Outdated++;
            }
            else if (!string.IsNullOrWhiteSpace(translation))
            {
                sheet.Translated++;

                // Translated, but nothing tells whether the original changed since: shown to be checked once.
                if (toCheck.Contains(entry.Key))
                {
                    sheet.Unchecked++;
                }
            }
        }

        return sheet;
    }

    /// <summary>
    /// Saves translated texts of a culture into a survey's draft, as the Translations page does: the texts of HTML items
    /// are sanitized, an empty text removes its translation, keys of items the draft doesn't have are left out, and only
    /// the texts that changed, or that the translator confirmed as current, stand for the current originals.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="culture">The culture, one of <see cref="ListCulturesAsync"/>.</param>
    /// <param name="edits">The texts.</param>
    /// <param name="expectedDraftModifiedUtc">When the texts were read from the draft; a draft changed since is not
    /// replaced (<see cref="SurveyErrorCode.Busy"/>). <see langword="null"/> skips the check.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see cref="SurveyErrorCode.None"/>, and how many texts were written or confirmed.</returns>
    public async Task<(SurveyErrorCode Error, int Written)> SaveAsync(Survey survey, string culture, IEnumerable<SurveyTranslationEdit> edits, DateTime? expectedDraftModifiedUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);

        var list = (edits ?? []).Where(edit => !string.IsNullOrEmpty(edit?.Key)).ToList();
        var draft = SurveyDefinitionCloner.Clone(survey.Draft) ?? new SurveyDefinition();
        var html = SurveyTextCatalog.Describe(draft).Where(entry => entry.IsHtml).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var texts = list.Select(edit => new KeyValuePair<string, string>(edit.Key, html.Contains(edit.Key) && !string.IsNullOrWhiteSpace(edit.Translation) ? _htmlSanitizer.Sanitize(edit.Translation) : edit.Translation));

        // Only the texts that changed, and those the translator confirmed as current, stand for the current originals:
        // saving leaves every other one out of date or to be checked.
        var confirmed = list
            .Where(edit => edit.Confirmed)
            .Select(edit => edit.Key)
            .ToHashSet(StringComparer.Ordinal);

        var written = SurveyTranslations.Merge(draft, culture, texts, overwrite: true, confirmed);
        var error = await _manager.SaveDraftAsync(survey, draft, expectedDraftModifiedUtc, cancellationToken);

        return (error, error == SurveyErrorCode.None ? written : 0);
    }
}
