using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Psa.Portal.Models;

/// <summary>
/// An account's portal setting: whether all its members see all its requests, not only their own (its portal
/// administrators always do).
/// </summary>
public sealed class PsaPortalAccountPart : ContentPart
{
    /// <summary>
    /// Gets or sets whether the account's members see all its requests in the portal.
    /// </summary>
    public bool ShareTicketsWithMembers { get; set; }
}

/// <summary>
/// Edits an account's portal setting on its page.
/// </summary>
internal sealed class PsaPortalAccountPartDisplayDriver : ContentPartDisplayDriver<PsaPortalAccountPart>
{
    public override IDisplayResult Edit(PsaPortalAccountPart part, BuildPartEditorContext context)
        => Initialize<PsaPortalAccountPartViewModel>(GetEditorShapeType(context), model => model.ShareTicketsWithMembers = part.ShareTicketsWithMembers);

    public override async Task<IDisplayResult> UpdateAsync(PsaPortalAccountPart part, UpdatePartEditorContext context)
    {
        var model = new PsaPortalAccountPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        part.ShareTicketsWithMembers = model.ShareTicketsWithMembers;

        return Edit(part, context);
    }
}

/// <summary>
/// The portal setting of an account.
/// </summary>
public class PsaPortalAccountPartViewModel
{
    public bool ShareTicketsWithMembers { get; set; }
}
