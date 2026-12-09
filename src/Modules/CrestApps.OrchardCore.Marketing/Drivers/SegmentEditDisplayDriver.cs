using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Marketing.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Marketing.Drivers;

/// <summary>
/// Builds and binds the editor of a segment, whose fields are grouped in cards by their placement. The segment's rules
/// (<see cref="SegmentEditorRules"/>) are checked here, so the admin page and the AI record tools refuse the same values.
/// The fields carry the driver's own prefix (<c>Segment.Name</c>), which the AI record tools need to replay the editor.
/// </summary>
internal sealed class SegmentEditDisplayDriver : DisplayDriver<Segment>
{
    private readonly SegmentEditorRules _rules;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    public SegmentEditDisplayDriver(
        SegmentEditorRules rules,
        ISiteService siteService,
        IStringLocalizer<SegmentEditDisplayDriver> stringLocalizer)
    {
        _rules = rules;
        _siteService = siteService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Segment segment, BuildEditorContext context)
    {
        return Combine(
            Initialize<SegmentEditViewModel>("SegmentGeneral_Edit", model => PopulateAsync(model, segment))
                .Location(l => l.Zone("Content", "1").Card(S["General"], "10")),
            Initialize<SegmentEditViewModel>("SegmentRules_Edit", model => PopulateAsync(model, segment))
                .Location(l => l.Zone("Content", "2").Card(S["Customers Who"], "20")));
    }

    public override async Task<IDisplayResult> UpdateAsync(Segment segment, UpdateEditorContext context)
    {
        var model = new SegmentEditViewModel();

        await context.Updater.TryUpdateModelAsync(
            model,
            Prefix,
            m => m.Name,
            m => m.Description,
            m => m.MinOrders,
            m => m.MaxOrders,
            m => m.MinSpent,
            m => m.MaxSpent,
            m => m.LastOrderAtLeastDaysAgo,
            m => m.LastOrderWithinDays,
            m => m.FirstOrderWithinDays,
            m => m.Country);

        foreach (var (field, message) in _rules.Validate(model))
        {
            // A problem of no one field shows in the page's summary.
            if (string.IsNullOrEmpty(field))
            {
                context.Updater.ModelState.AddModelError(string.Empty, message);
            }
            else
            {
                context.Updater.ModelState.AddModelError(Prefix, field, message);
            }
        }

        SegmentEditorRules.Apply(model, segment);

        return Edit(segment, context);
    }

    private async ValueTask PopulateAsync(SegmentEditViewModel model, Segment segment)
    {
        SegmentEditorRules.Populate(segment, model);
        model.StoreCurrency = (await _siteService.GetSettingsAsync<CheckoutSettings>()).Currency;
    }
}
