using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows and the fields of the layouts of the agencies' files.
/// </summary>
internal sealed class PayrollFileLayoutDisplayDriver : DisplayDriver<PayrollFileLayout>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<PayrollFileLayoutDisplayDriver>("Layout");
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    internal readonly IStringLocalizer S;

    public PayrollFileLayoutDisplayDriver(IStringLocalizer<PayrollFileLayoutDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(PayrollFileLayout entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{entry.File} {entry.Name}".ToLowerInvariant();
        }

        return CombineAsync(
            View("PayrollFileLayout_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("PayrollFileLayout_Tags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("PayrollFileLayout_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("PayrollFileLayout_ActionsMenu_SummaryAdmin", entry).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(PayrollFileLayout entry, BuildEditorContext context)
        => Initialize<PayrollFileLayoutViewModel>("PayrollFileLayoutFields_Edit", model => Fill(model, entry)).Location(l => l.Zone("Content", "1").Card(_cardSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(PayrollFileLayout entry, UpdateEditorContext context)
    {
        var model = new PayrollFileLayoutViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        entry.Format = model.Format;
        entry.File = model.File;
        entry.Name = model.Name;
        entry.FirstYear = model.FirstYear;
        entry.LastYear = model.LastYear;
        entry.SourceTitle = model.SourceTitle?.Trim();
        entry.SourceUrl = model.SourceUrl?.Trim();

        try
        {
            entry.Layout = string.IsNullOrWhiteSpace(model.Layout) ? null : JsonNode.Parse(model.Layout) as JsonObject;
        }
        catch (JsonException)
        {
            // The handler refuses a record without a layout, and the editor shows what was typed.
            entry.Layout = null;
        }

        return Edit(entry, context);
    }

    private void Fill(PayrollFileLayoutViewModel model, PayrollFileLayout entry)
    {
        model.Format = entry.Format;
        model.File = entry.File;
        model.Name = entry.Name;
        model.FirstYear = entry.FirstYear;
        model.LastYear = entry.LastYear;
        model.Layout = entry.Layout?.ToJsonString(_indented);
        model.SourceTitle = entry.SourceTitle;
        model.SourceUrl = entry.SourceUrl;
        model.Formats =
        [
            new(S["State W-2 file"], nameof(PayrollFileLayoutFormat.StateW2)),
            new(S["State wage file"], nameof(PayrollFileLayoutFormat.StateWages)),
            new(S["Forms 1099-NEC"], nameof(PayrollFileLayoutFormat.ContractorForms)),
        ];
    }
}
