using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Renders the questions of a move, each section in a card of its own, and reads the answers.
/// </summary>
internal sealed class MoodleQuestionnaireDisplayDriver : DisplayDriver<MoodleQuestionnaire>
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleQuestionnaireDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleQuestionnaireDisplayDriver(IStringLocalizer<MoodleQuestionnaireDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(MoodleQuestionnaire questionnaire, BuildEditorContext context)
        => Combine([.. questionnaire.Resolved.Sections.Select((set, index) =>
        {
            var position = (index + 1).ToString(CultureInfo.InvariantCulture);

            return Initialize<MoodleQuestionSetViewModel>("MoodleQuestionSet_Edit", model => Fill(model, set, questionnaire))
                .Differentiator(set.Section.Name)
                .Prefix(GetPrefix(set))
                .Location(l => l.Zone("Content", position).Card(set.Section.Title, position));
        })]);

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(MoodleQuestionnaire questionnaire, UpdateEditorContext context)
    {
        questionnaire.Posted = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var set in questionnaire.Resolved.Sections)
        {
            var model = new MoodleQuestionSetViewModel();
            await context.Updater.TryUpdateModelAsync(model, GetPrefix(set));

            for (var i = 0; i < model.Questions.Count; i++)
            {
                var posted = model.Questions[i];

                // Only what is asked can be answered. Another person may have taken a backup away in the meantime.
                if (set.Questions.FirstOrDefault(question => question.Key == posted.Key) is not { } question)
                {
                    continue;
                }

                questionnaire.Posted[question.Key] = posted.Answer;

                if (posted.Confirmed)
                {
                    questionnaire.Confirmed.Add(question.Key);
                }

                Validate(questionnaire, question, posted, $"{GetPrefix(set)}.{nameof(model.Questions)}[{i}]", context);
            }
        }

        return Edit(questionnaire, context);
    }

    private void Validate(MoodleQuestionnaire questionnaire, MoodleMappingQuestion question, MoodleQuestionViewModel posted, string prefix, UpdateEditorContext context)
    {
        if (string.IsNullOrEmpty(posted.Answer))
        {
            return;
        }

        if (question.FindOption(posted.Answer) is not { } option)
        {
            context.Updater.ModelState.AddModelError(prefix, nameof(posted.Answer), S["Choose one of the answers for '{0}'.", question.Title]);
        }
        else if (option.Warning is not null && !posted.Confirmed && questionnaire.Resolved.Saved.Get(question.Key) != posted.Answer)
        {
            context.Updater.ModelState.AddModelError(prefix, nameof(posted.Confirmed), S["Confirm the answer for '{0}', or choose another one.", question.Title]);
        }
    }

    private static void Fill(MoodleQuestionSetViewModel model, MoodleQuestionSet set, MoodleQuestionnaire questionnaire)
    {
        var resolved = questionnaire.Resolved;

        model.Description = set.Section.Description.Value;
        model.Questions =
        [
            .. set.Questions.Select(question =>
            {
                var saved = question.FindOption(resolved.Saved.Get(question.Key))?.Value;
                var answer = questionnaire.Posted is null ? saved ?? question.Suggestion : questionnaire.Posted.TryGetValue(question.Key, out var posted) ? posted : null;

                return new MoodleQuestionViewModel
                {
                    Key = question.Key,
                    Question = question,
                    Answer = answer,
                    Confirmed = questionnaire.Confirmed.Contains(question.Key) || (saved is not null && saved == answer),
                    IsSuggestion = saved is null && !string.IsNullOrEmpty(answer) && answer == question.Suggestion,
                    IsMissing = string.IsNullOrEmpty(answer),
                };
            }),
        ];
    }

    private string GetPrefix(MoodleQuestionSet set)
        => Prefix + "." + set.Section.Name;
}
