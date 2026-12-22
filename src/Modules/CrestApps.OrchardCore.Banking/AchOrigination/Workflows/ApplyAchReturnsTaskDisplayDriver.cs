using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

/// <summary>
/// Edits the Apply ACH Returns task.
/// </summary>
public sealed class ApplyAchReturnsTaskDisplayDriver : ActivityDisplayDriver<ApplyAchReturnsTask, ApplyAchReturnsTaskViewModel>
{
    private static readonly LocalizationSource _returnsSource = LocalizationSource.Create<ApplyAchReturnsTaskDisplayDriver>("Returns");

    /// <inheritdoc />
    public override IDisplayResult Edit(ApplyAchReturnsTask activity, BuildEditorContext context)
        => Initialize<ApplyAchReturnsTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivity(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_returnsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(ApplyAchReturnsTask activity, ApplyAchReturnsTaskViewModel model)
    {
        model.FileText = activity.FileText?.Expression;
        model.ApplyNotices = activity.ApplyNotices;
    }

    /// <inheritdoc />
    protected override void UpdateActivity(ApplyAchReturnsTaskViewModel model, ApplyAchReturnsTask activity)
    {
        activity.FileText = new WorkflowExpression<string>(model.FileText?.Trim());
        activity.ApplyNotices = model.ApplyNotices;
    }
}
