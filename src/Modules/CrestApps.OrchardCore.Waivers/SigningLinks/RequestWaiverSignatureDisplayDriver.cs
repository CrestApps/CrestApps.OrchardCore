using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Waivers.SigningLinks;

/// <summary>
/// The editor of a waiver signing link: who it is for, and who signs, in their own cards. The posted fields keep their
/// names, so the page's action binds them.
/// </summary>
internal sealed class RequestWaiverSignatureDisplayDriver : DisplayDriver<RequestWaiverSignatureViewModel>
{
    private static readonly LocalizationSource _forSource = LocalizationSource.Create<RequestWaiverSignatureDisplayDriver>("Who it is for");
    private static readonly LocalizationSource _signerSource = LocalizationSource.Create<RequestWaiverSignatureDisplayDriver>("Who signs");

    /// <inheritdoc/>
    public override IDisplayResult Edit(RequestWaiverSignatureViewModel model, BuildEditorContext context)
        => Combine(
            Initialize<RequestWaiverSignatureViewModel>("RequestWaiverSignatureFor_Edit", m => Copy(model, m))
                .Location(l => l.Zone("Content", "1").Card(_forSource, "10")),
            Initialize<RequestWaiverSignatureViewModel>("RequestWaiverSignatureSigner_Edit", m => Copy(model, m))
                .Location(l => l.Zone("Content", "2").Card(_signerSource, "20")));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(RequestWaiverSignatureViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(
            model,
            Prefix,
            m => m.SignedFor,
            m => m.Relationship,
            m => m.SignerName,
            m => m.SignerEmail,
            m => m.Message);

        return Edit(model, context);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(RequestWaiverSignatureViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Copy(RequestWaiverSignatureViewModel from, RequestWaiverSignatureViewModel to)
    {
        to.SignedFor = from.SignedFor;
        to.Relationship = from.Relationship;
        to.SignerName = from.SignerName;
        to.SignerEmail = from.SignerEmail;
        to.Message = from.Message;
        to.Document = from.Document;
    }
}
