using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Surveys.ViewModels;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Describes the logic of a survey's draft in plain words: when each page and question shows, where each branch goes,
/// when each ending ends the survey, and the problems to fix before publishing. The logic overview page and the AI tools
/// read it.
/// </summary>
public sealed class SurveyLogicDescriber
{
    private readonly ISurveyDefinitionValidator _validator;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyLogicDescriber"/> class.
    /// </summary>
    /// <param name="validator">The definition validator.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public SurveyLogicDescriber(
        ISurveyDefinitionValidator validator,
        IStringLocalizer<SurveyLogicDescriber> stringLocalizer)
    {
        _validator = validator;
        S = stringLocalizer;
    }

    /// <summary>
    /// Describes the logic of a survey's draft.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The logic, page by page, the endings and the draft's problems.</returns>
    public async Task<SurveyLogicViewModel> DescribeAsync(Survey survey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        var definition = survey.Draft ?? new SurveyDefinition();
        var describer = new SurveyRuleDescriber(definition, S);
        var model = new SurveyLogicViewModel { Survey = survey };

        for (var i = 0; i < definition.Pages.Count; i++)
        {
            var page = definition.Pages[i];
            var logic = new SurveyLogicPageViewModel { Title = string.IsNullOrWhiteSpace(page.Title) ? S["Page {0}", i + 1] : page.Title };

            if (page.Visibility is { Mode: not VisibilityMode.Always } visibility)
            {
                logic.Lines.Add(visibility.Mode == VisibilityMode.ShowWhen
                    ? S["The page shows when {0}.", describer.Describe(visibility.Rule)]
                    : S["The page hides when {0}.", describer.Describe(visibility.Rule)]);
            }

            foreach (var question in page.Questions.Where(question => question.Visibility is { Mode: not VisibilityMode.Always }))
            {
                var title = string.IsNullOrWhiteSpace(question.Title) ? question.Name : question.Title;

                logic.Lines.Add(question.Visibility.Mode == VisibilityMode.ShowWhen
                    ? S["“{0}” shows when {1}.", title, describer.Describe(question.Visibility.Rule)]
                    : S["“{0}” hides when {1}.", title, describer.Describe(question.Visibility.Rule)]);
            }

            foreach (var branch in page.Branches)
            {
                var target = branch.TargetKind == BranchTargetKind.Ending
                    ? definition.Endings.FirstOrDefault(ending => ending.Id == branch.TargetId)?.Title ?? S["an ending"]
                    : definition.Pages.FirstOrDefault(other => other.Id == branch.TargetId)?.Title ?? S["a later page"];

                logic.Lines.Add(S["When {0}, the survey goes to {1}.", describer.Describe(branch.Rule), target]);
            }

            if (logic.Lines.Count == 0)
            {
                logic.Lines.Add(S["Every question shows, and the next page follows."]);
            }

            model.Pages.Add(logic);
        }

        foreach (var ending in definition.Endings)
        {
            var title = string.IsNullOrWhiteSpace(ending.Title) ? ending.Name : ending.Title;

            model.Endings.Add(ending.IsDefault
                ? S["“{0}” is the default ending.", title]
                : S["“{0}” ends the survey when {1}.", title, describer.Describe(ending.Condition?.Rule)]);
        }

        model.Problems = (await _validator.ValidateAsync(survey, definition, cancellationToken)).Messages;

        return model;
    }
}
