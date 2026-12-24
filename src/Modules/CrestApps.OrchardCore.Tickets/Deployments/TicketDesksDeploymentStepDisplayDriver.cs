using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Deployments;

/// <summary>
/// Shows the desks deployment step.
/// </summary>
internal sealed class TicketDesksDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, TicketDesksDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<TicketDesksDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketDesksDeploymentStepDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketDesksDeploymentStepDisplayDriver(IStringLocalizer<TicketDesksDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Display(TicketDesksDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("TicketDesksDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("TicketDesksDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    /// <inheritdoc/>
    public override IDisplayResult Edit(TicketDesksDeploymentStep step, BuildEditorContext context)
        => View("TicketDesksDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}
