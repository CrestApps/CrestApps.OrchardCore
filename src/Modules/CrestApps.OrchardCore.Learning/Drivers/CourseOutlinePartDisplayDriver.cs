using OrchardCore;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.ViewModels;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Drivers;

/// <summary>
/// The editor of the course outline. It lists the sections, then every item the course contains, so an author places
/// each item in a section, orders it and says whether it counts toward completion. Items are added with Orchard's list
/// of the course; this editor only arranges them.
/// </summary>
internal sealed class CourseOutlinePartDisplayDriver : ContentPartDisplayDriver<CourseOutlinePart>
{
    private const int BlankSections = 2;

    private readonly CourseOutlineEditor _outlineEditor;

    public CourseOutlinePartDisplayDriver(CourseOutlineEditor outlineEditor)
    {
        _outlineEditor = outlineEditor;
    }

    public override IDisplayResult Edit(CourseOutlinePart part, BuildPartEditorContext context)
    {
        return Initialize<CourseOutlinePartViewModel>(GetEditorShapeType(context), async model =>
        {
            await _outlineEditor.FillAsync(model, part, context.IsNew);

            var order = model.Sections.Count;

            for (var index = 0; index < BlankSections; index++)
            {
                model.Sections.Add(new CourseOutlineSectionViewModel { Id = IdGenerator.GenerateId(), Order = ++order });
            }
        });
    }

    public override async Task<IDisplayResult> UpdateAsync(CourseOutlinePart part, UpdatePartEditorContext context)
    {
        var model = new CourseOutlinePartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        CourseOutlineEditor.Apply(part, model);

        return Edit(part, context);
    }
}
