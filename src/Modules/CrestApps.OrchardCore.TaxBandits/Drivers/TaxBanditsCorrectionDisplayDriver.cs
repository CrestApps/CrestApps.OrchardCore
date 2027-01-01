using System.Globalization;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.TaxBandits.ViewModels;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TaxBandits.Drivers;

/// <summary>
/// What Form 941-X asks and the amended filing doesn't say: when the mistake was found, why the amounts change, and what
/// becomes of tax that was paid too much.
/// </summary>
internal sealed class TaxBanditsCorrectionDisplayDriver : DisplayDriver<EFileSubmissionRequest>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<TaxBanditsCorrectionDisplayDriver>("Through TaxBandits");

    private readonly TaxBanditsCorrectionReader _corrections;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public TaxBanditsCorrectionDisplayDriver(TaxBanditsCorrectionReader corrections, ILocalClock localClock, IStringLocalizer<TaxBanditsCorrectionDisplayDriver> stringLocalizer)
    {
        _corrections = corrections;
        _localClock = localClock;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(EFileSubmissionRequest request, BuildEditorContext context)
    {
        if (!TryGetFiling(request, out var filing))
        {
            return null;
        }

        return Initialize<TaxBanditsCorrectionViewModel>("TaxBanditsCorrection_Edit", async model =>
        {
            var lines = await _corrections.ListLinesAsync(filing);
            var choices = request.Options.Count > 0 ? new Dictionary<string, string>(request.Options, StringComparer.Ordinal) : await _corrections.GetLastChoicesAsync(filing);

            model.FoundOn = DateOnly.TryParseExact(choices.GetValueOrDefault(TaxBanditsOptions.FoundOn), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var found)
                ? found
                : DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

            // What a person typed on the filing is the start of the explanation.
            model.Explanation = choices.GetValueOrDefault(TaxBanditsOptions.Explanation)
                ?? string.Join(" ", filing.Corrections.Select(correction => correction.Reason).Where(reason => !string.IsNullOrWhiteSpace(reason)).Distinct(StringComparer.Ordinal));
            model.WageStatementsFiled = choices.GetValueOrDefault(TaxBanditsOptions.WageStatementsFiled) == bool.TrueString;
            model.NetsBoth = choices.GetValueOrDefault(TaxBanditsOptions.NetsBoth) == bool.TrueString;
            model.BalancePayment = choices.GetValueOrDefault(TaxBanditsOptions.BalancePayment) ?? TaxBanditsChoices.Eftps;
            model.OverpaidTax = choices.GetValueOrDefault(TaxBanditsOptions.OverpaidTax) ?? TaxBanditsChoices.Adjust;
            model.EmployeeShare = choices.GetValueOrDefault(TaxBanditsOptions.EmployeeShare);

            if (lines?.Sum(line => line.Tax ?? 0) > 0)
            {
                model.BalancePayments =
                [
                    new SelectListItem(S["Electronic Federal Tax Payment System (EFTPS)"], TaxBanditsChoices.Eftps),
                    new SelectListItem(S["Check or money order"], TaxBanditsChoices.Check),
                ];
            }

            if (TaxBanditsCorrectionWriter.IsOverreported(lines))
            {
                model.OverpaidTaxes =
                [
                    new SelectListItem(S["Credit it to the quarter the form is filed in (line 1)"], TaxBanditsChoices.Adjust),
                    new SelectListItem(S["Claim a refund (line 2)"], TaxBanditsChoices.Claim),
                ];
                model.EmployeeShares =
                [
                    new SelectListItem(S["It was repaid to them"], TaxBanditsChoices.Repaid),
                    new SelectListItem(S["They agreed in writing to the claim"], TaxBanditsChoices.Consent),
                    new SelectListItem(S["It was never withheld from their pay"], TaxBanditsChoices.NotWithheld),
                ];
            }
        }).Location(l => l.Zone("Content", "2").Card(_cardSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(EFileSubmissionRequest request, UpdateEditorContext context)
    {
        if (!TryGetFiling(request, out _))
        {
            return null;
        }

        var model = new TaxBanditsCorrectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // Another channel keeps none of them.
        if (request.Transport == TaxBanditsConstants.TransportName || string.IsNullOrEmpty(request.Transport))
        {
            Set(TaxBanditsOptions.FoundOn, model.FoundOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Set(TaxBanditsOptions.Explanation, model.Explanation);
            Set(TaxBanditsOptions.WageStatementsFiled, model.WageStatementsFiled ? bool.TrueString : null);
            Set(TaxBanditsOptions.NetsBoth, model.NetsBoth ? bool.TrueString : null);
            Set(TaxBanditsOptions.BalancePayment, model.BalancePayment);
            Set(TaxBanditsOptions.OverpaidTax, model.OverpaidTax);
            Set(TaxBanditsOptions.EmployeeShare, model.EmployeeShare);
        }

        return Edit(request, context);

        void Set(string name, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                request.Options[name] = value.Trim();
            }
        }
    }

    private static bool TryGetFiling(EFileSubmissionRequest request, out PayrollFiling filing)
    {
        filing = request.Target?.Document as PayrollFiling;

        return TaxBanditsForms.CanFile(filing) && TaxBanditsForms.NameOf(filing) == TaxBanditsForms.Form941X;
    }
}
