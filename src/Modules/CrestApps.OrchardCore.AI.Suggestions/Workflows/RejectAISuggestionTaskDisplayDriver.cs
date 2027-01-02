using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>
/// Edits the <see cref="RejectAISuggestionTask"/>.
/// </summary>
public sealed class RejectAISuggestionTaskDisplayDriver : ActivityDisplayDriver<RejectAISuggestionTask, RejectAISuggestionTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<RejectAISuggestionTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RejectAISuggestionTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RejectAISuggestionTaskDisplayDriver(IStringLocalizer<RejectAISuggestionTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(RejectAISuggestionTask activity, BuildEditorContext context)
        => Initialize<RejectAISuggestionTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(RejectAISuggestionTask activity, RejectAISuggestionTaskViewModel model)
    {
        model.Suggestion = activity.Suggestion;
        model.Reason = activity.Reason;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(RejectAISuggestionTaskViewModel model, RejectAISuggestionTask activity)
    {
        activity.Suggestion = model.Suggestion;
        activity.Reason = model.Reason;
    }
}
