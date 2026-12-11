using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Builds and updates the designer's question editor and survey-wide settings editor over a draft. It tells the editors
/// which survey and draft they edit first (<see cref="SurveyDesignerContext"/>: the questions a rule may read, whether
/// scoring is on), and refuses a question code another question or a variable of the draft uses. The designer and the AI
/// tools edit a draft through it.
/// </summary>
public sealed class SurveyDesignerEditors
{
    private readonly SurveyDesignerContext _designerContext;
    private readonly IDisplayManager<SurveyQuestion> _questionDisplayManager;
    private readonly IDisplayManager<SurveyDefinition> _definitionDisplayManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyDesignerEditors"/> class.
    /// </summary>
    /// <param name="designerContext">The survey and draft the editors of this request edit.</param>
    /// <param name="questionDisplayManager">The question editor.</param>
    /// <param name="definitionDisplayManager">The survey-wide settings editor.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public SurveyDesignerEditors(
        SurveyDesignerContext designerContext,
        IDisplayManager<SurveyQuestion> questionDisplayManager,
        IDisplayManager<SurveyDefinition> definitionDisplayManager,
        IStringLocalizer<SurveyDesignerEditors> stringLocalizer)
    {
        _designerContext = designerContext;
        _questionDisplayManager = questionDisplayManager;
        _definitionDisplayManager = definitionDisplayManager;
        S = stringLocalizer;
    }

    /// <summary>
    /// Tells the editors of this request which survey and definition they edit.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="definition">The definition edited: the draft, or the copy of it that is saved.</param>
    public void UseDraft(Survey survey, SurveyDefinition definition)
    {
        _designerContext.Survey = survey;
        _designerContext.Definition = definition;
    }

    /// <summary>
    /// Builds the editor of a question of a draft.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="definition">The draft the question belongs to.</param>
    /// <param name="question">The question.</param>
    /// <param name="updater">The model updater.</param>
    /// <returns>The editor.</returns>
    public Task<IShape> BuildQuestionEditorAsync(Survey survey, SurveyDefinition definition, SurveyQuestion question, IUpdateModel updater)
    {
        UseDraft(survey, definition);

        return _questionDisplayManager.BuildEditorAsync(question, updater, false);
    }

    /// <summary>
    /// Updates a question of a draft from its editor and refuses a code another question or a variable of the draft uses.
    /// The question is changed in place; the caller saves the draft when the updater's model state is valid.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="draft">The draft the question belongs to.</param>
    /// <param name="question">The question.</param>
    /// <param name="updater">The model updater.</param>
    /// <returns>The editor.</returns>
    public async Task<IShape> UpdateQuestionEditorAsync(Survey survey, SurveyDefinition draft, SurveyQuestion question, IUpdateModel updater)
    {
        ArgumentNullException.ThrowIfNull(updater);

        UseDraft(survey, draft);

        var editor = await _questionDisplayManager.UpdateEditorAsync(question, updater, false);

        if (IsQuestionCodeTaken(draft, question))
        {
            updater.ModelState.AddModelError(string.Empty, S["Another question or variable uses the code {0}.", question.Name]);
        }

        return editor;
    }

    /// <summary>
    /// Builds the survey-wide settings editor of a draft.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="definition">The draft.</param>
    /// <param name="updater">The model updater.</param>
    /// <returns>The editor.</returns>
    public Task<IShape> BuildSettingsEditorAsync(Survey survey, SurveyDefinition definition, IUpdateModel updater)
    {
        UseDraft(survey, definition);

        return _definitionDisplayManager.BuildEditorAsync(definition, updater, false);
    }

    /// <summary>
    /// Updates the survey-wide settings of a draft from its editor. The draft is changed in place; the caller saves it
    /// when the updater's model state is valid.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="draft">The draft.</param>
    /// <param name="updater">The model updater.</param>
    /// <returns>The editor.</returns>
    public Task<IShape> UpdateSettingsEditorAsync(Survey survey, SurveyDefinition draft, IUpdateModel updater)
    {
        UseDraft(survey, draft);

        return _definitionDisplayManager.UpdateEditorAsync(draft, updater, false);
    }

    /// <summary>
    /// Gets whether another question or a variable of a definition uses a question's code.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="question">The question.</param>
    /// <returns><see langword="true"/> when the code is taken.</returns>
    public static bool IsQuestionCodeTaken(SurveyDefinition definition, SurveyQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        if (definition is null)
        {
            return false;
        }

        return SurveyDefinitions.Questions(definition).Any(item => item.Question.Id != question.Id && string.Equals(item.Question.Name, question.Name, StringComparison.OrdinalIgnoreCase))
            || definition.Variables.Any(variable => string.Equals(variable.Name, question.Name, StringComparison.OrdinalIgnoreCase));
    }
}
