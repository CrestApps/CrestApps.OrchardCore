using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Waivers.Drivers;

/// <summary>
/// The row of a signature in the list of signed waivers, in both admin list layouts: who it is for and who signed,
/// the document and version, when and how, and whether it still counts.
/// </summary>
internal sealed class WaiverSignatureDisplayDriver : DisplayDriver<WaiverSignature>
{
    private readonly WaiverDocumentStore _documentStore;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly Dictionary<string, WaiverDocument> _documents = new(StringComparer.Ordinal);

    private string _timeZoneId;

    public WaiverSignatureDisplayDriver(
        WaiverDocumentStore documentStore,
        ISiteService siteService,
        IClock clock)
    {
        _documentStore = documentStore;
        _siteService = siteService;
        _clock = clock;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(WaiverSignature signature, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        var row = await GetRowAsync(signature);

        return Combine(
            View("WaiverSignature_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("WaiverSignature_Description_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("WaiverSignature_Status_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("WaiverSignature_Signed_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Signed:5"),
            View("WaiverSignature_Buttons_SummaryAdmin", row).Location("Actions:5"));
    }

    private async Task<WaiverSignatureRow> GetRowAsync(WaiverSignature signature)
    {
        if (!_documents.TryGetValue(signature.DocumentId ?? string.Empty, out var document))
        {
            document = string.IsNullOrEmpty(signature.DocumentId) ? null : await _documentStore.FindByIdAsync(signature.DocumentId);
            _documents[signature.DocumentId ?? string.Empty] = document;
        }

        _timeZoneId ??= CalendarTime.NormalizeZoneId((await _siteService.GetSiteSettingsAsync())?.TimeZoneId) ?? "UTC";

        return new WaiverSignatureRow
        {
            Signature = signature,
            Document = document,

            // Whether this signature alone still counts: its version is recent enough and its interval has not passed.
            Standing = document is null ? null : WaiverStandings.Evaluate(document, [signature], _clock.UtcNow, _timeZoneId),
        };
    }
}
