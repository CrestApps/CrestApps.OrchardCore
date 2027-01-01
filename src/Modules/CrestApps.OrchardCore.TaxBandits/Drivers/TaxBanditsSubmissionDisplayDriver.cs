using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.TaxBandits.ViewModels;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Drivers;

/// <summary>
/// The choices a federal payroll return needs when it goes through TaxBandits and the filing doesn't say: how a balance
/// is paid, what becomes of an overpayment, and on Form 940 the state and the exempt payments.
/// </summary>
internal sealed class TaxBanditsSubmissionDisplayDriver : DisplayDriver<EFileSubmissionRequest>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<TaxBanditsSubmissionDisplayDriver>("Through TaxBandits");

    private readonly IEmployerManager _employers;

    internal readonly IStringLocalizer S;

    public TaxBanditsSubmissionDisplayDriver(IEmployerManager employers, IStringLocalizer<TaxBanditsSubmissionDisplayDriver> stringLocalizer)
    {
        _employers = employers;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(EFileSubmissionRequest request, BuildEditorContext context)
    {
        if (request.Target?.Document is not PayrollFiling filing || !TaxBanditsForms.CanFile(filing) || !Asks(filing))
        {
            return null;
        }

        return Initialize<TaxBanditsSubmissionViewModel>("TaxBanditsSubmission_Edit", async model =>
        {
            var (due, overpaid) = TaxBanditsForms.BalanceOf(filing);

            model.BalancePayment = request.Options.TryGetValue(TaxBanditsOptions.BalancePayment, out var payment) ? payment : TaxBanditsChoices.Eftps;
            model.Overpayment = request.Options.TryGetValue(TaxBanditsOptions.Overpayment, out var overpayment) ? overpayment : TaxBanditsChoices.ApplyToNextReturn;
            model.UnemploymentState = request.Options.TryGetValue(TaxBanditsOptions.UnemploymentState, out var state) ? state : await StateOfAsync(filing);
            model.ExemptPayments = request.Options.TryGetValue(TaxBanditsOptions.ExemptPayments, out var exempt) ? exempt.Split(',', StringSplitOptions.RemoveEmptyEntries) : [];

            model.Explanation = request.Options.TryGetValue(TaxBanditsOptions.Explanation, out var explanation) ? explanation : null;
            model.AsksExplanation = AsksExplanation(filing);
            model.VermontApproved = request.Options.ContainsKey(TaxBanditsOptions.VermontApproved);
            model.AsksVermontApproval = AsksVermontApproval(filing);

            if (due > 0)
            {
                model.BalancePayments =
                [
                    new SelectListItem(S["Electronic Federal Tax Payment System (EFTPS)"], TaxBanditsChoices.Eftps),
                    new SelectListItem(S["Check or money order"], TaxBanditsChoices.Check),
                ];
            }

            if (overpaid > 0)
            {
                model.Overpayments =
                [
                    new SelectListItem(S["Apply it to the next return"], TaxBanditsChoices.ApplyToNextReturn),
                    new SelectListItem(S["Refund it by check"], TaxBanditsChoices.Refund),
                ];
            }

            if (AsksState(filing))
            {
                model.UnemploymentStates = [.. TaxBanditsChoices.UnemploymentStates.Select(code => new SelectListItem(code, code))];
            }

            if (AsksExempt(filing))
            {
                model.ExemptReasons =
                [
                    new SelectListItem(S["Fringe benefits"], "IsFringeBenfs"),
                    new SelectListItem(S["Group-term life insurance"], "IsGrpTermLifeIns"),
                    new SelectListItem(S["Retirement or pension"], "IsRetrmntOrPension"),
                    new SelectListItem(S["Dependent care"], "IsDepCare"),
                    new SelectListItem(S["Other"], "IsOtherExempt"),
                ];
            }
        }).Location(l => l.Zone("Content", "2").Card(_cardSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(EFileSubmissionRequest request, UpdateEditorContext context)
    {
        if (request.Target?.Document is not PayrollFiling filing || !TaxBanditsForms.CanFile(filing) || !Asks(filing))
        {
            return null;
        }

        var model = new TaxBanditsSubmissionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // Another channel keeps none of them.
        if (request.Transport == TaxBanditsConstants.TransportName || string.IsNullOrEmpty(request.Transport))
        {
            Set(TaxBanditsOptions.BalancePayment, model.BalancePayment);
            Set(TaxBanditsOptions.Overpayment, model.Overpayment);
            Set(TaxBanditsOptions.UnemploymentState, model.UnemploymentState);
            Set(TaxBanditsOptions.Explanation, model.Explanation);
            Set(TaxBanditsOptions.VermontApproved, model.VermontApproved && AsksVermontApproval(filing) ? bool.TrueString : null);
            Set(TaxBanditsOptions.ExemptPayments, string.Join(',', (model.ExemptPayments ?? []).Where(TaxBanditsChoices.ExemptPayments.Contains)));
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

    private static bool Asks(PayrollFiling filing)
        => string.IsNullOrEmpty(filing.AmendsId) && (TaxBanditsForms.BalanceOf(filing) is not (<= 0, <= 0) || AsksState(filing) || AsksExempt(filing) || AsksExplanation(filing) || AsksVermontApproval(filing));

    // Schedule A lists the states of an employer that needs one.
    private static bool AsksState(PayrollFiling filing)
        => TaxBanditsForms.NameOf(filing.Form) == "Form940" && !filing.Schedules.Any(schedule => schedule.Name == FutaCreditReductionSchedule.ScheduleName);

    private static bool AsksExempt(PayrollFiling filing)
        => TaxBanditsForms.NameOf(filing.Form) == "Form940" && filing.Boxes.GetValueOrDefault("4") > 0;

    // Georgia asks the reason of an adjustment.
    private static bool AsksExplanation(PayrollFiling filing)
        => string.Equals(filing.Form, "US-GA-G7", StringComparison.OrdinalIgnoreCase) && filing.Boxes.GetValueOrDefault("C") != 0;

    private static bool AsksVermontApproval(PayrollFiling filing)
        => TaxBanditsForms.NameOf(filing.Form) == TaxBanditsStateReturns.VermontWages;

    // The state of the employer's registrations when there is only one.
    private async Task<string> StateOfAsync(PayrollFiling filing)
    {
        var states = (await _employers.FindByIdAsync(filing.EmployerId))?.Registrations
            .Select(registration => registration.Jurisdiction?.ToUpperInvariant())
            .Where(jurisdiction => jurisdiction is { Length: 5 } && jurisdiction.StartsWith("US-", StringComparison.Ordinal))
            .Select(jurisdiction => jurisdiction[3..])
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return states is [var only] ? only : null;
    }
}
