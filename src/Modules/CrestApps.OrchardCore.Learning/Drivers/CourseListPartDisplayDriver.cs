using System.Globalization;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Drivers;

/// <summary>
/// Shows the courses of a <see cref="CourseListPart"/>, read through the catalog, so a page lists what the catalog lists.
/// </summary>
internal sealed class CourseListPartDisplayDriver : ContentPartDisplayDriver<CourseListPart>
{
    private readonly CourseCatalogService _catalog;
    private readonly CourseCategoryService _categories;

    internal readonly IStringLocalizer S;

    public CourseListPartDisplayDriver(
        CourseCatalogService catalog,
        CourseCategoryService categories,
        IStringLocalizer<CourseListPartDisplayDriver> stringLocalizer)
    {
        _catalog = catalog;
        _categories = categories;
        S = stringLocalizer;
    }

    public override IDisplayResult Display(CourseListPart part, BuildPartDisplayContext context)
    {
        return Initialize<CourseListPartViewModel>("CourseListPart", async model =>
        {
            model.Heading = part.Heading;
            model.CategoryId = part.CategoryId;
            model.Count = Math.Clamp(part.Count, 1, CourseListPart.MaximumCount);
            model.Catalog = await _catalog.BuildAsync(part.CategoryId, null, new Pager(new PagerParameters(), model.Count));
        }).Location("Detail", "Content:20");
    }

    public override IDisplayResult Edit(CourseListPart part, BuildPartEditorContext context)
    {
        return Initialize<CourseListPartViewModel>(GetEditorShapeType(context), async model =>
        {
            model.Heading = part.Heading;
            model.CategoryId = part.CategoryId;
            model.Count = part.Count;

            var tree = await _categories.GetTreeAsync();

            if (tree.Nodes.Count > 0)
            {
                model.Categories =
                [
                    new SelectListItem(S["All courses"], string.Empty),
                    .. tree.Nodes.Select(node => new SelectListItem(tree.GetPathText(node.Id), node.Id)),
                ];
            }
        });
    }

    public override async Task<IDisplayResult> UpdateAsync(CourseListPart part, UpdatePartEditorContext context)
    {
        var model = new CourseListPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.Count is < 1 or > CourseListPart.MaximumCount)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.Count), S["Show from 1 to {0} courses.", CourseListPart.MaximumCount.ToString(CultureInfo.CurrentCulture)]);
        }

        part.Heading = model.Heading?.Trim();
        part.CategoryId = string.IsNullOrEmpty(model.CategoryId) ? null : model.CategoryId;
        part.Count = model.Count;

        return Edit(part, context);
    }
}
