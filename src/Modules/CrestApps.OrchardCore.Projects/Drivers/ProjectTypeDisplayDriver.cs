using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Drivers;

/// <summary>
/// Shows a project type in the list (List and Grid layouts), and its editor.
/// </summary>
internal sealed class ProjectTypeDisplayDriver : DisplayDriver<ProjectType>
{
    private static readonly LocalizationSource _projectTypeSource = LocalizationSource.Create<ProjectTypeDisplayDriver>("Project type");

    private readonly ICatalog<ProjectTemplate> _templates;

    internal readonly IStringLocalizer S;

    public ProjectTypeDisplayDriver(ICatalog<ProjectTemplate> templates, IStringLocalizer<ProjectTypeDisplayDriver> stringLocalizer)
    {
        _templates = templates;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(ProjectType type, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = (type.Name ?? string.Empty).ToLowerInvariant();
        }

        return CombineAsync(
            View("ProjectType_Fields_SummaryAdmin", type)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ProjectType_Tags_SummaryAdmin", type)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("ProjectType_Buttons_SummaryAdmin", type).Location("Actions:5"),
            View("ProjectType_ActionsMenu_SummaryAdmin", type).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(ProjectType type, BuildEditorContext context)
        => Initialize<ProjectTypeViewModel>("ProjectTypeFields_Edit", async model =>
        {
            model.Name = type.Name;
            model.Description = type.Description;
            model.BillingMethod = type.BillingMethod;
            model.DefaultTemplateId = type.DefaultTemplateId;
            model.Active = type.Active;
            model.Templates = [.. (await _templates.GetAllAsync())
                .Where(template => template.Active || template.ItemId == type.DefaultTemplateId)
                .OrderBy(template => template.Name, StringComparer.OrdinalIgnoreCase)
                .Select(template => new SelectListItem(template.Name, template.ItemId, template.ItemId == type.DefaultTemplateId))];
        }).Location(l => l.Zone("Content", "1").Card(_projectTypeSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(ProjectType type, UpdateEditorContext context)
    {
        var model = new ProjectTypeViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        type.Name = model.Name;
        type.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        type.BillingMethod = model.BillingMethod;
        type.DefaultTemplateId = string.IsNullOrEmpty(model.DefaultTemplateId) ? null : model.DefaultTemplateId;
        type.Active = model.Active;

        return Edit(type, context);
    }
}
