using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.TenantHierarchy.Workflows;

/// <summary>
/// The editor of the task that creates a child tenant.
/// </summary>
public sealed class CreateChildTenantTaskDisplayDriver : ActivityDisplayDriver<CreateChildTenantTask, CreateChildTenantTaskViewModel>
{
    /// <inheritdoc/>
    public override IDisplayResult Edit(CreateChildTenantTask activity, BuildEditorContext context)
        => Initialize<CreateChildTenantTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.Settings, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(CreateChildTenantTask activity, CreateChildTenantTaskViewModel model)
    {
        model.DisplayName = activity.DisplayName;
        model.Slug = activity.Slug;
        model.Description = activity.Description;
        model.RecipeName = activity.RecipeName;
        model.Owner = activity.Owner;
        model.OutputName = activity.OutputName;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(CreateChildTenantTaskViewModel model, CreateChildTenantTask activity)
    {
        activity.DisplayName = model.DisplayName?.Trim();
        activity.Slug = model.Slug?.Trim();
        activity.Description = model.Description?.Trim();
        activity.RecipeName = model.RecipeName?.Trim();
        activity.Owner = model.Owner?.Trim();
        activity.OutputName = model.OutputName?.Trim();
    }
}
