using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ContactCenter.Drivers;

internal sealed class ActivityQueueGroupDisplayDriver : DisplayDriver<ActivityQueueGroup>
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivityQueueGroupDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ActivityQueueGroupDisplayDriver(IStringLocalizer<ActivityQueueGroupDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(ActivityQueueGroup group, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = group.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("ActivityQueueGroup_Fields_SummaryAdmin", group)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ActivityQueueGroup_Description_SummaryAdmin", group)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5")
                .RenderWhen(() => Task.FromResult(!string.IsNullOrWhiteSpace(group.Description))),
            View("ActivityQueueGroup_Buttons_SummaryAdmin", group).Location("Actions:5"),
            View("ActivityQueueGroup_DefaultMeta_SummaryAdmin", group)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5")
        );
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(ActivityQueueGroup group, BuildEditorContext context)
    {
        return Initialize<ActivityQueueGroupViewModel>("ActivityQueueGroupFields_Edit", model =>
        {
            model.Id = group.ItemId;
            model.Name = group.Name;
            model.Description = group.Description;
        }).Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "1"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ActivityQueueGroup group, UpdateEditorContext context)
    {
        var model = new ActivityQueueGroupViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);


        group.Name = model.Name?.Trim();
        group.Description = model.Description?.Trim();

        return Edit(group, context);
    }
}
