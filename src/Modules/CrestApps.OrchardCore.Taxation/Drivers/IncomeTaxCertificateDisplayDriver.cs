using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Taxation.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Drivers;

/// <summary>
/// The rows and the fields of the withholding certificates.
/// </summary>
internal sealed class IncomeTaxCertificateDisplayDriver : DisplayDriver<IncomeTaxCertificate>
{
    // Empty lines at the end of the form, to add to it.
    private const int BlankFields = 2;

    private static readonly LocalizationSource _certificateSource = LocalizationSource.Create<IncomeTaxCertificateDisplayDriver>("Certificate");
    private static readonly LocalizationSource _linesSource = LocalizationSource.Create<IncomeTaxCertificateDisplayDriver>("Lines");

    internal readonly IStringLocalizer S;

    public IncomeTaxCertificateDisplayDriver(IStringLocalizer<IncomeTaxCertificateDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(IncomeTaxCertificate certificate, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{certificate.Name} {certificate.Jurisdiction}".ToLowerInvariant();
        }

        return CombineAsync(
            View("IncomeTaxCertificate_Fields_SummaryAdmin", certificate)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("IncomeTaxCertificate_Tags_SummaryAdmin", certificate)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("IncomeTaxCertificate_Buttons_SummaryAdmin", certificate).Location("Actions:5"),
            View("IncomeTaxCertificate_ActionsMenu_SummaryAdmin", certificate).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(IncomeTaxCertificate certificate, BuildEditorContext context)
    {
        void Populate(IncomeTaxCertificateViewModel model)
        {
            model.Jurisdiction = certificate.Jurisdiction;
            model.Name = certificate.Name;
            model.ExemptionEndsMonth = certificate.ExemptionEndsMonth;
            model.ExemptionEndsDay = certificate.ExemptionEndsDay;
            model.EffectiveFrom = certificate.EffectiveFrom;
            model.EffectiveTo = certificate.EffectiveTo;
            model.Fields = [.. (certificate.Fields ?? []).Select(field => new IncomeTaxCertificateFieldViewModel
            {
                Name = field.Name,
                Label = field.Label,
                Kind = field.Kind,
                Choices = string.Join('\n', (field.Choices ?? []).Select(choice => $"{choice.Value} = {choice.Label}")),
                ByPayer = field.ByPayer,
            })];

            for (var i = 0; i < BlankFields; i++)
            {
                model.Fields.Add(new IncomeTaxCertificateFieldViewModel());
            }

            model.Kinds =
            [
                new SelectListItem(S["Text"], nameof(ElectionFieldKind.Text)),
                new SelectListItem(S["Whole number"], nameof(ElectionFieldKind.Integer)),
                new SelectListItem(S["Amount"], nameof(ElectionFieldKind.Amount)),
                new SelectListItem(S["Yes or no"], nameof(ElectionFieldKind.Boolean)),
                new SelectListItem(S["Choice"], nameof(ElectionFieldKind.Choice)),
                new SelectListItem(S["Date"], nameof(ElectionFieldKind.Date)),
            ];
        }

        return Combine(
            Initialize<IncomeTaxCertificateViewModel>("IncomeTaxCertificateFields_Edit", Populate).Location(l => l.Zone("Content", "1").Card(_certificateSource, "10")),
            Initialize<IncomeTaxCertificateViewModel>("IncomeTaxCertificateLines_Edit", Populate).Location(l => l.Zone("Content", "2").Card(_linesSource, "20")));
    }

    public override async Task<IDisplayResult> UpdateAsync(IncomeTaxCertificate certificate, UpdateEditorContext context)
    {
        var model = new IncomeTaxCertificateViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        certificate.Jurisdiction = model.Jurisdiction;
        certificate.Name = model.Name;
        certificate.ExemptionEndsMonth = model.ExemptionEndsMonth;
        certificate.ExemptionEndsDay = model.ExemptionEndsDay;
        certificate.EffectiveFrom = model.EffectiveFrom;
        certificate.EffectiveTo = model.EffectiveTo;

        // A line with neither a name nor a label is a blank one, or one somebody cleared.
        certificate.Fields = [.. (model.Fields ?? [])
            .Where(field => !string.IsNullOrWhiteSpace(field.Name) || !string.IsNullOrWhiteSpace(field.Label))
            .Select(field => new IncomeTaxCertificateField
            {
                Name = field.Name,
                Label = field.Label,
                Kind = field.Kind,
                Choices = field.Kind == ElectionFieldKind.Choice ? Choices(field.Choices) : [],
                ByPayer = field.ByPayer,
            })];

        return Edit(certificate, context);
    }

    private static List<IncomeTaxCertificateChoice> Choices(string text)
        => [.. (text ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('=', 2, StringSplitOptions.TrimEntries))
            .Select(parts => new IncomeTaxCertificateChoice { Value = parts[0], Label = parts.Length > 1 ? parts[1] : parts[0] })];
}
