using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.Tools.Services;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.AI.Workflows.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;

namespace CrestApps.OrchardCore.AI.Workflows.Drivers;

/// <summary>
/// Display driver that contributes the AI tool instances selection to the
/// <see cref="AICompletionWithConfigTask"/> workflow activity Capabilities tab. The selection is stored
/// on the embedded interaction so the shared completion context builder resolves the instances at execution time.
/// </summary>
public sealed class AICompletionWithConfigToolInstancesDisplayDriver : DisplayDriver<IActivity, AICompletionWithConfigTask>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AICompletionWithConfigToolInstancesDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _toolsSource = LocalizationSource.Create<AICompletionWithConfigToolInstancesDisplayDriver>("Tools");

    private readonly IAIToolInstanceAccessor _instanceAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionWithConfigToolInstancesDisplayDriver"/> class.
    /// </summary>
    /// <param name="instanceAccessor">The accessor used to resolve the instances the current user may assign.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AICompletionWithConfigToolInstancesDisplayDriver(
        IAIToolInstanceAccessor instanceAccessor,
        IStringLocalizer<AICompletionWithConfigToolInstancesDisplayDriver> stringLocalizer)
    {
        _instanceAccessor = instanceAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AICompletionWithConfigTask activity, BuildEditorContext context)
    {
        var accessibleInstances = await _instanceAccessor.GetAccessibleInstancesAsync();

        if (accessibleInstances.Count == 0)
        {
            return null;
        }

        return Initialize<EditToolInstancesViewModel>("EditToolInstances_Edit", model =>
        {
            var interaction = activity.Interaction;

            var selectedNames = interaction.GetOrCreate<AIToolInstanceMetadata>().ToolInstanceNames ?? [];

            model.Instances = accessibleInstances
                .Select(instance => new ToolInstanceEntry
                {
                    Name = instance.Name,
                    Description = instance.Description,
                    IsSelected = selectedNames.Contains(instance.Name, StringComparer.OrdinalIgnoreCase),
                })
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }).Location(l => l.Zone("Content", "4").Tab(_capabilitiesSource, "3").Card(_toolsSource, "10"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AICompletionWithConfigTask activity, UpdateEditorContext context)
    {
        var accessibleInstances = await _instanceAccessor.GetAccessibleInstancesAsync();

        if (accessibleInstances.Count == 0)
        {
            return null;
        }

        var model = new EditToolInstancesViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var selectedNames = model.Instances?
            .Where(entry => entry.IsSelected)
            .Select(entry => entry.Name);

        var interaction = activity.Interaction;

        var metadata = interaction.GetOrCreate<AIToolInstanceMetadata>();

        metadata.ToolInstanceNames = selectedNames is null
            ? []
            : accessibleInstances
                .Select(instance => instance.Name)
                .Intersect(selectedNames, StringComparer.OrdinalIgnoreCase)
                .ToArray();

        interaction.Put(metadata);

        activity.Interaction = interaction;

        return await EditAsync(activity, context);
    }
}
