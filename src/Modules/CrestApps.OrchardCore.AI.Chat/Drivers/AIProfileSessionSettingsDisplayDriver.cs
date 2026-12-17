using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Chat.Drivers;

/// <summary>
/// Display driver for the AI profile session settings shape.
/// </summary>
public sealed class AIProfileSessionSettingsDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _dataProcessingAndMetricsSource = LocalizationSource.Create<AIProfileSessionSettingsDisplayDriver>("Data processing and metrics");
    private static readonly LocalizationSource _sessionsSource = LocalizationSource.Create<AIProfileSessionSettingsDisplayDriver>("Sessions");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileSessionSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileSessionSettingsDisplayDriver(
        IStringLocalizer<AIProfileSessionSettingsDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        return Initialize<EditAIProfileSessionSettingsViewModel>("AIProfileSessionSettings_Edit", model =>
        {
            var dataExtractionSettings = profile.GetSettings<AIProfileDataExtractionSettings>();
            model.SessionInactivityTimeoutInMinutes = dataExtractionSettings.SessionInactivityTimeoutInMinutes;
        }).Location(l => l.Zone("Content", "1").Tab(_dataProcessingAndMetricsSource, "10").Card(_sessionsSource, "1"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        var model = new EditAIProfileSessionSettingsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.SessionInactivityTimeoutInMinutes < 1)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.SessionInactivityTimeoutInMinutes), S["Session inactivity timeout must be at least 1 minute."]);
        }

        profile.AlterSettings<AIProfileDataExtractionSettings>(settings =>
        {
            settings.SessionInactivityTimeoutInMinutes = model.SessionInactivityTimeoutInMinutes;
        });

        return Edit(profile, context);
    }
}
