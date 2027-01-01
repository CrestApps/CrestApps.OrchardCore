using CrestApps.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.TaxBandits.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.TaxBandits.Drivers;

/// <summary>
/// The TaxBandits card of an employer: the kind of business, the title of the person who signs, the PIN that signs its
/// returns, and what Form W-3 says of it.
/// </summary>
internal sealed class TaxBanditsEmployerDisplayDriver : DisplayDriver<Employer>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<TaxBanditsEmployerDisplayDriver>("TaxBandits");

    private const int LicenseLength = 7;

    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    public TaxBanditsEmployerDisplayDriver(IServiceProvider serviceProvider, IStringLocalizer<TaxBanditsEmployerDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Employer employer, BuildEditorContext context)
        => Initialize<TaxBanditsEmployerViewModel>("TaxBanditsEmployer_Edit", model =>
        {
            var settings = employer.GetTaxBanditsSettings();

            model.Signer = TaxBanditsBusinessTypes.Allows(settings.BusinessType, settings.SignerTitle) ? $"{settings.BusinessType}|{settings.SignerTitle}" : null;
            model.SignatureMethod = settings.SignatureMethod;
            model.Pin = settings.StoredPin.ToInput();
            model.HasPin = settings.StoredPin.IsSet;
            model.Signers =
            [
                .. TaxBanditsBusinessTypes.SignerTitles.SelectMany(type =>
                {
                    var group = new SelectListGroup { Name = TaxBanditsLabels.BusinessType(type.Key, S) };

                    return type.Value.Select(title => new SelectListItem(TaxBanditsLabels.SignerTitle(title, S), $"{type.Key}|{title}") { Group = group });
                }),
            ];
            model.SignatureMethods =
            [
                new SelectListItem(S["The employer's online signature PIN (10 digits)"], nameof(TaxBanditsSignatureMethod.OnlineSignaturePin)),
                new SelectListItem(S["A reporting agent's PIN (5 digits)"], nameof(TaxBanditsSignatureMethod.ReportingAgent)),
            ];
            model.KindOfEmployer = settings.KindOfEmployer ?? TaxBanditsEmployerKinds.DefaultEmployer;
            model.KindOfPayer = settings.KindOfPayer ?? TaxBanditsEmployerKinds.DefaultPayer;
            model.MaineProcessorLicense = settings.MaineProcessorLicense;
            model.AsksMaineProcessorLicense = AsksMaineProcessorLicense(employer);
            model.KindsOfEmployer = [.. TaxBanditsEmployerKinds.Employers.Select(kind => new SelectListItem(TaxBanditsLabels.KindOfEmployer(kind, S), kind))];
            model.KindsOfPayer = [.. TaxBanditsEmployerKinds.Payers.Select(kind => new SelectListItem(TaxBanditsLabels.KindOfPayer(kind, S), kind))];
        }).Location(l => l.Zone("Content", "6").Card(_cardSource, "59"));

    public override async Task<IDisplayResult> UpdateAsync(Employer employer, UpdateEditorContext context)
    {
        var model = new TaxBanditsEmployerViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var settings = employer.GetTaxBanditsSettings();
        var signer = model.Signer?.Split('|');

        if (string.IsNullOrEmpty(model.Signer))
        {
            settings.BusinessType = null;
            settings.SignerTitle = null;
        }
        else if (signer is [var businessType, var signerTitle] && TaxBanditsBusinessTypes.Allows(businessType, signerTitle))
        {
            settings.BusinessType = businessType;
            settings.SignerTitle = signerTitle;
        }
        else
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Signer), S["Choose a title from the list."]);
        }

        var entered = model.RemovePin ? null : model.Pin?.Value?.Trim();
        var length = model.SignatureMethod == TaxBanditsSignatureMethod.ReportingAgent ? 5 : 10;

        if (!string.IsNullOrEmpty(entered) && (entered.Length != length || !entered.All(char.IsAsciiDigit)))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Pin), S["The PIN has {0} digits.", length]);
        }
        else if (string.IsNullOrEmpty(entered) && !model.RemovePin && settings.StoredPin.ProtectedValue is not null && string.IsNullOrEmpty(settings.PinSecretName) && settings.SignatureMethod != model.SignatureMethod)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Pin), S["Enter the PIN again: the saved one is of the other kind."]);
        }
        else
        {
            (settings.Pin, settings.PinSecretName) = await _serviceProvider.ApplySecretAsync(
                TaxBanditsConstants.ProtectionPurpose, settings.StoredPin, model.Pin, context.Updater.ModelState, $"{Prefix}.{nameof(model.Pin)}", model.RemovePin);
            settings.SignatureMethod = model.SignatureMethod;
        }

        settings.KindOfEmployer = TaxBanditsEmployerKinds.Employers.Contains(model.KindOfEmployer) ? model.KindOfEmployer : settings.KindOfEmployer;
        settings.KindOfPayer = TaxBanditsEmployerKinds.Payers.Contains(model.KindOfPayer) ? model.KindOfPayer : settings.KindOfPayer;

        if (AsksMaineProcessorLicense(employer))
        {
            var license = model.MaineProcessorLicense?.Trim();

            settings.MaineProcessorLicense = string.IsNullOrEmpty(license) ? null : license.ToUpperInvariant();

            if (settings.MaineProcessorLicense is { Length: not LicenseLength })
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaineProcessorLicense), S["Maine's license number has {0} characters.", LicenseLength]);
            }
        }

        employer.Put(settings);

        return Edit(employer, context);
    }

    private static bool AsksMaineProcessorLicense(Employer employer)
        => employer.Registrations?.Any(registration => string.Equals(registration.Jurisdiction, "US-ME", StringComparison.OrdinalIgnoreCase)) == true;
}
