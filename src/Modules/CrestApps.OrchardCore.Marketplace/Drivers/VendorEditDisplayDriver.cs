using System.Globalization;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Marketplace.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Marketplace.Drivers;

/// <summary>
/// Builds and binds the editor of a vendor, whose fields are grouped in cards by their placement. The vendor's rules
/// (<see cref="VendorRules"/>) are checked here, so the admin page and the AI record tools refuse the same values.
/// </summary>
internal sealed class VendorEditDisplayDriver : DisplayDriver<Vendor>
{
    private readonly VendorRules _rules;

    internal readonly IStringLocalizer S;

    public VendorEditDisplayDriver(
        VendorRules rules,
        IStringLocalizer<VendorEditDisplayDriver> stringLocalizer)
    {
        _rules = rules;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Vendor vendor, BuildEditorContext context)
    {
        return Combine(
            Initialize<VendorEditViewModel>("VendorDetails_Edit", model => Populate(vendor, model))
                .Location(l => l.Zone("Content", "1").Card(S["Vendor"], "10")),
            Initialize<VendorEditViewModel>("VendorCommission_Edit", model => Populate(vendor, model))
                .Location(l => l.Zone("Content", "2").Card(S["Commission"], "20")));
    }

    public override async Task<IDisplayResult> UpdateAsync(Vendor vendor, UpdateEditorContext context)
    {
        var model = new VendorEditViewModel();

        await context.Updater.TryUpdateModelAsync(
            model,
            Prefix,
            m => m.Name,
            m => m.Email,
            m => m.UserNames,
            m => m.Country,
            m => m.Status,
            m => m.CommissionPercent);

        foreach (var (field, message) in await _rules.ApplyAsync(model, vendor))
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        return Edit(vendor, context);
    }

    // The fields keep the names the page posts.
    protected override void BuildPrefix(Vendor model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Populate(Vendor vendor, VendorEditViewModel model)
    {
        model.Name = vendor.Name;
        model.Email = vendor.Email;
        model.UserNames = string.Join(Environment.NewLine, vendor.UserNames ?? []);
        model.CommissionPercent = vendor.CommissionPercent?.ToString(CultureInfo.InvariantCulture);
        model.Country = vendor.Country;
        model.Status = vendor.Status;
    }
}
