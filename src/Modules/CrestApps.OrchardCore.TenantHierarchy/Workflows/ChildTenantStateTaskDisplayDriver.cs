using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.TenantHierarchy.Workflows;

/// <summary>
/// The editor of the tasks that suspend and resume child tenants.
/// </summary>
/// <typeparam name="TActivity">The task type.</typeparam>
public sealed class ChildTenantStateTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, ChildTenantStateTaskViewModel>
    where TActivity : ChildTenantStateTaskActivity<TActivity>, ITask
{
    /// <inheritdoc/>
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<ChildTenantStateTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.Settings, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(TActivity activity, ChildTenantStateTaskViewModel model)
    {
        model.TenantName = activity.TenantName;
        model.Owner = activity.Owner;
        model.AllOfOwner = activity.AllOfOwner;
        model.Reason = (activity as SuspendChildTenantTask)?.Reason;
        model.IncludeSuspendedByPerson = (activity as ResumeChildTenantTask)?.IncludeSuspendedByPerson == true;
        model.OutputName = activity.OutputName;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(ChildTenantStateTaskViewModel model, TActivity activity)
    {
        activity.TenantName = model.TenantName?.Trim();
        activity.Owner = model.Owner?.Trim();
        activity.AllOfOwner = model.AllOfOwner;
        activity.OutputName = model.OutputName?.Trim();

        switch (activity)
        {
            case SuspendChildTenantTask suspend:
                suspend.Reason = model.Reason?.Trim();
                break;
            case ResumeChildTenantTask resume:
                resume.IncludeSuspendedByPerson = model.IncludeSuspendedByPerson;
                break;
        }
    }
}
