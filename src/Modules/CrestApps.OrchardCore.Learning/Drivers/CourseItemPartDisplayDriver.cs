using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Drivers;

/// <summary>
/// The editor of the course item part: how the item is completed, whether it is graded and in which gradebook category
/// of its course, whether it is a free preview and when it opens. The kind comes from the content type and never
/// changes on an item.
/// </summary>
internal sealed class CourseItemPartDisplayDriver : ContentPartDisplayDriver<CourseItemPart>
{
    private readonly CourseEditorOptions _editorOptions;
    private readonly CourseItemSettingsEditor _itemEditor;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public CourseItemPartDisplayDriver(
        CourseEditorOptions editorOptions,
        CourseItemSettingsEditor itemEditor,
        IServiceProvider services,
        IStringLocalizer<CourseItemPartDisplayDriver> stringLocalizer)
    {
        _editorOptions = editorOptions;
        _itemEditor = itemEditor;
        _services = services;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(CourseItemPart part, BuildPartEditorContext context)
    {
        return Initialize<CourseItemPartViewModel>(GetEditorShapeType(context), async model =>
        {
            var settings = context.TypePartDefinition.GetSettings<CourseItemPartSettings>();
            var kind = _itemEditor.FindKind(part, settings);

            await _itemEditor.FillAsync(model, part, settings);

            // The audiences of the Users module, when its User Audiences feature is on.
            if (_services.GetService<IUserAudienceService>() is { } audiences)
            {
                model.AudienceOptions.Add(new SelectListItem(S["No audience"], string.Empty, string.IsNullOrEmpty(model.RestrictedAudience)));

                foreach (var audience in await audiences.ListAsync())
                {
                    model.AudienceOptions.Add(new SelectListItem(audience.DisplayName ?? audience.Name, audience.Name, audience.Name == model.RestrictedAudience));
                }
            }

            foreach (var candidate in kind?.CompletionModes ?? [model.CompletionMode ?? CompletionModes.Viewed])
            {
                model.CompletionModeOptions.Add(new SelectListItem(ModeText(candidate), candidate, candidate == model.CompletionMode));
            }

            var courseId = CourseItemSettingsEditor.CourseIdOf(part.ContentItem);

            model.ItemOptions = await _editorOptions.GetItemOptionsAsync(courseId, part.ContentItem.ContentItemId, S["Opens with the course"], model.AfterItemId);

            var categories = await _editorOptions.GetGradeCategoriesAsync(courseId);

            if (categories.Count > 0)
            {
                model.GradeCategoryOptions.Add(new SelectListItem(S["No category"], string.Empty, string.IsNullOrEmpty(part.GradeCategoryId)));

                foreach (var category in categories)
                {
                    model.GradeCategoryOptions.Add(new SelectListItem(category.Name, category.Id, category.Id == part.GradeCategoryId));
                }
            }
        });
    }

    public override async Task<IDisplayResult> UpdateAsync(CourseItemPart part, UpdatePartEditorContext context)
    {
        var model = new CourseItemPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        foreach (var error in await _itemEditor.UpdateAsync(part, model, context.TypePartDefinition.GetSettings<CourseItemPartSettings>()))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + error.Field, error.Message);
        }

        return Edit(part, context);
    }

    private string ModeText(string mode)
        => mode switch
        {
            CompletionModes.Viewed => S["When the learner opens it"],
            CompletionModes.MarkedDone => S["When the learner marks it done"],
            CompletionModes.MinimumTime => S["After a minimum time on it"],
            CompletionModes.Watched => S["When the learner has watched enough of the video"],
            CompletionModes.Acknowledged => S["When the learner confirms the statement"],
            CompletionModes.Submitted => S["When the learner hands in work"],
            CompletionModes.Graded => S["When the work is graded"],
            CompletionModes.Passed => S["When the learner passes"],
            CompletionModes.Attended => S["When the learner attends"],
            CompletionModes.PackageReported => S["When the package reports it complete"],
            CompletionModes.MinimumScore => S["When the score reaches the pass mark, whatever the package reports"],
            _ => mode,
        };
}
