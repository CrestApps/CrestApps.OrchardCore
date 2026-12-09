using CrestApps.OrchardCore.Surveys.Core.Banks;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Surveys.AI.Drivers;

/// <summary>
/// The fields of a question bank the record tools (<c>saveRecord</c>) set: the fields of the bank's admin form. The admin
/// form posts its own view model; this editor exists for the record tools' editor replay only and is never rendered.
/// The bank's rules are the bank manager's (<see cref="QuestionBankManager.ValidateBankAsync"/>), checked by the record
/// kind before a save.
/// </summary>
internal sealed class QuestionBankRecordEditorDriver : DisplayDriver<QuestionBank>
{
    /// <inheritdoc />
    public override IDisplayResult Edit(QuestionBank bank, BuildEditorContext context)
        => Initialize<QuestionBankRecordViewModel>("QuestionBankRecord_Edit", model =>
        {
            model.Name = bank.Name;
            model.Title = bank.Title;
            model.Description = bank.Description;
            model.Tags = string.Join(", ", bank.Tags ?? []);
        }).Location("Content:1");

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(QuestionBank bank, UpdateEditorContext context)
    {
        var model = new QuestionBankRecordViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // As the bank's form applies its fields.
        bank.Name = model.Name;
        bank.Title = model.Title;
        bank.Description = model.Description;
        bank.Tags = BankQuestionEditor.SplitTags(model.Tags);

        return Edit(bank, context);
    }
}

/// <summary>
/// The fields of a survey template the record tools (<c>saveRecord</c>) set: the template form's fields but its questions,
/// which are copied from a survey (<c>createSurveyTemplateFromSurvey</c>) and kept as they are. The rules are the template
/// editor's (<see cref="SurveyTemplateEditor.ApplyAsync"/>), as on the template form. This editor exists for the record
/// tools' editor replay only and is never rendered.
/// </summary>
internal sealed class SurveyTemplateRecordEditorDriver : DisplayDriver<SurveyTemplate>
{
    private readonly SurveyTemplateEditor _editor;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyTemplateRecordEditorDriver"/> class.
    /// </summary>
    /// <param name="editor">The template editor.</param>
    /// <param name="httpContextAccessor">The request, for the user.</param>
    public SurveyTemplateRecordEditorDriver(SurveyTemplateEditor editor, IHttpContextAccessor httpContextAccessor)
    {
        _editor = editor;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(SurveyTemplate template, BuildEditorContext context)
        => Initialize<SurveyTemplateRecordViewModel>("SurveyTemplateRecord_Edit", model =>
        {
            model.Title = template.Title;
            model.Name = template.Name;
            model.Description = template.Description;
            model.Kind = template.Kind;
            model.Icon = template.Icon;
            model.Position = template.Position;
        }).Location("Content:1");

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(SurveyTemplate template, UpdateEditorContext context)
    {
        var model = new SurveyTemplateRecordViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var errors = await _editor.ApplyAsync(_httpContextAccessor.HttpContext?.User, template, new SurveyTemplateFields
        {
            Title = model.Title,
            Name = model.Name,
            Description = model.Description,
            Kind = model.Kind,
            Icon = model.Icon,
            Position = model.Position,
            KeepDefinition = !context.IsNew,
        }, context.IsNew);

        foreach (var error in errors)
        {
            context.Updater.ModelState.AddModelError($"{Prefix}.{error.Field}", error.Message);
        }

        return Edit(template, context);
    }
}

/// <summary>
/// The fields of a question bank the record tools set.
/// </summary>
public class QuestionBankRecordViewModel
{
    /// <summary>
    /// Gets or sets the technical name: lowercase letters, digits and dashes.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the tags, separated by commas.
    /// </summary>
    public string Tags { get; set; }
}

/// <summary>
/// The fields of a survey template the record tools set.
/// </summary>
public class SurveyTemplateRecordViewModel
{
    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the technical name, made from the title when empty.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the description shown when a survey is created.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the kind of survey the template makes: survey, quiz or poll.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the icon class.
    /// </summary>
    public string Icon { get; set; }

    /// <summary>
    /// Gets or sets the position among the templates.
    /// </summary>
    public int Position { get; set; }
}
