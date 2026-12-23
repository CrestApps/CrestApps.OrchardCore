using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Signatures.Drivers;

/// <summary>
/// The row of a signature request in the admin list, in both layouts: the document and the signer, where the request
/// stands, when it was sent and signed, and the action to open it.
/// </summary>
internal sealed class SignatureRequestDisplayDriver : DisplayDriver<SignatureRequest>
{
    private readonly IClock _clock;

    public SignatureRequestDisplayDriver(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(SignatureRequest request, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        var row = new SignatureRequestRow
        {
            Request = request,
            Status = request.GetStatus(_clock.UtcNow),
        };

        return Task.FromResult<IDisplayResult>(Combine(
            View("SignatureRequest_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Document:1"),
            View("SignatureRequest_Description_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Signer:1"),
            View("SignatureRequest_Status_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("SignatureRequest_Dates_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Sent:5"),
            View("SignatureRequest_Buttons_SummaryAdmin", row).Location("Actions:5")));
    }
}
