using CrestApps.OrchardCore.Omnichannel.Core.Models;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Drivers;

/// <summary>
/// Adds the Consents card to the page of a contact: what the person agreed to for each of their numbers and addresses.
/// </summary>
internal sealed class ContactConsentGrantsDisplayDriver : ContentDisplayDriver
{
    public override bool CanHandleModel(ContentItem contentItem)
        => contentItem.Has<OmnichannelContactPart>();

    public override IDisplayResult Display(ContentItem contentItem, BuildDisplayContext context)
    {
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin)
        {
            return null;
        }

        return View("ContactConsentGrants", contentItem)
            .Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:15");
    }
}
