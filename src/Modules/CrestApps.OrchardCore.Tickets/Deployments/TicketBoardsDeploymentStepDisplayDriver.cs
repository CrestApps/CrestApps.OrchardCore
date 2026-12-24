using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Deployments;

/// <summary>
/// Shows the ticket boards deployment step.
/// </summary>
internal sealed class TicketBoardsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, TicketBoardsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<TicketBoardsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardsDeploymentStepDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketBoardsDeploymentStepDisplayDriver(IStringLocalizer<TicketBoardsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Display(TicketBoardsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("TicketBoardsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("TicketBoardsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    /// <inheritdoc/>
    public override IDisplayResult Edit(TicketBoardsDeploymentStep step, BuildEditorContext context)
        => View("TicketBoardsDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}
