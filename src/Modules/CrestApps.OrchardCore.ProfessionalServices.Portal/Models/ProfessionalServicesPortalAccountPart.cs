using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Models;

/// <summary>
/// An account's portal setting: whether all its members see all its requests, not only their own (its portal
/// administrators always do).
/// </summary>
public sealed class ProfessionalServicesPortalAccountPart : ContentPart
{
    /// <summary>
    /// Gets or sets whether the account's members see all its requests in the portal.
    /// </summary>
    public bool ShareTicketsWithMembers { get; set; }
}

/// <summary>
/// Edits an account's portal setting on its page.
/// </summary>
internal sealed class ProfessionalServicesPortalAccountPartDisplayDriver : ContentPartDisplayDriver<ProfessionalServicesPortalAccountPart>
{
    public override IDisplayResult Edit(ProfessionalServicesPortalAccountPart part, BuildPartEditorContext context)
        => Initialize<ProfessionalServicesPortalAccountPartViewModel>(GetEditorShapeType(context), model => model.ShareTicketsWithMembers = part.ShareTicketsWithMembers);

    public override async Task<IDisplayResult> UpdateAsync(ProfessionalServicesPortalAccountPart part, UpdatePartEditorContext context)
    {
        var model = new ProfessionalServicesPortalAccountPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        part.ShareTicketsWithMembers = model.ShareTicketsWithMembers;

        return Edit(part, context);
    }
}

/// <summary>
/// The portal setting of an account.
/// </summary>
public class ProfessionalServicesPortalAccountPartViewModel
{
    public bool ShareTicketsWithMembers { get; set; }
}
