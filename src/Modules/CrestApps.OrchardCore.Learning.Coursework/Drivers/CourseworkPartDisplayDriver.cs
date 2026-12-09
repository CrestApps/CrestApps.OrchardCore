using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Learning.Coursework.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.DisplayManagement.Views;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Coursework.Drivers;

/// <summary>
/// The editor of the coursework part: the due date in the editor's time zone, the late policy, what the learner hands
/// in, the file rules, resubmission, and the rubric or points the work is graded against.
/// </summary>
internal sealed class CourseworkPartDisplayDriver : ContentPartDisplayDriver<CourseworkPart>
{
    private readonly ISession _session;
    private readonly CourseworkSettingsEditor _editor;

    internal readonly IStringLocalizer S;

    public CourseworkPartDisplayDriver(ISession session, CourseworkSettingsEditor editor, IStringLocalizer<CourseworkPartDisplayDriver> stringLocalizer)
    {
        _session = session;
        _editor = editor;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(CourseworkPart part, BuildPartEditorContext context)
        => Initialize<CourseworkPartViewModel>(GetEditorShapeType(context), async model =>
        {
            await _editor.FillAsync(model, part);
            model.CourseworkId = part.ContentItem.ContentItemId;
            model.IsNew = context.IsNew;

            await PopulateOptionsAsync(model);
        });

    public override async Task<IDisplayResult> UpdateAsync(CourseworkPart part, UpdatePartEditorContext context)
    {
        var model = new CourseworkPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        foreach (var (field, message) in await _editor.ApplyAsync(part, model))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + field, message);
        }

        return Edit(part, context);
    }

    private async Task PopulateOptionsAsync(CourseworkPartViewModel model)
    {
        var rubrics = await _session.QueryIndex<ContentItemIndex>(index => index.ContentType == CourseworkConstants.ContentTypes.Rubric && index.Published)
            .OrderBy(index => index.DisplayText)
            .Take(500)
            .ListAsync();

        model.RubricOptions = rubrics
            .Select(rubric => new SelectListItem(rubric.DisplayText, rubric.ContentItemId, rubric.ContentItemId == model.RubricId))
            .ToList();
        model.SubmissionTypeOptions =
        [
            new SelectListItem(S["Text or files, or both"], nameof(CourseworkSubmissionType.TextAndFiles), model.SubmissionType == CourseworkSubmissionType.TextAndFiles),
            new SelectListItem(S["Text only"], nameof(CourseworkSubmissionType.Text), model.SubmissionType == CourseworkSubmissionType.Text),
            new SelectListItem(S["Files only"], nameof(CourseworkSubmissionType.Files), model.SubmissionType == CourseworkSubmissionType.Files),
            new SelectListItem(S["Nothing: a grader signs it off"], nameof(CourseworkSubmissionType.SignOff), model.SubmissionType == CourseworkSubmissionType.SignOff),
        ];
        model.MaxFilesLimit = _editor.MaxFilesLimit;
        model.MaxFileSizeMbLimit = _editor.MaxFileSizeMbLimit;
    }
}
