using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The hours an agreement covers on its editor, with how they stand in the current period.
/// </summary>
internal sealed class AgreementHoursDisplayDriver : DisplayDriver<Agreement>
{
    private static readonly LocalizationSource _coveredHoursSource = LocalizationSource.Create<AgreementHoursDisplayDriver>("Covered hours");

    private readonly IAgreementBalanceService _balances;

    internal readonly IStringLocalizer S;

    public AgreementHoursDisplayDriver(IAgreementBalanceService balances, IStringLocalizer<AgreementHoursDisplayDriver> stringLocalizer)
    {
        _balances = balances;
        S = stringLocalizer;
    }

    /// <summary>
    /// The name the card's fields are posted under, apart from the General card's: both have a <c>Kind</c>.
    /// </summary>
    internal const string FieldPrefix = "AgreementHours";

    /// <inheritdoc/>
    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
        => !AgreementEntitlementsDisplayDriver.IsLegacy(agreement) ? null : Initialize<AgreementHoursViewModel>("AgreementHours_Edit", async model =>
        {
            var hours = agreement.Hours ?? new AgreementHours();

            model.Kind = hours.Kind;
            model.Hours = hours.Hours;
            model.RoundingMinutes = hours.RoundingMinutes;

            if (!context.IsNew && hours.Kind != AgreementHoursKind.None)
            {
                model.Balance = await _balances.GetBalanceAsync(agreement);
            }
        }).Location(l => l.Zone("Content", "2").Card(_coveredHoursSource, "20"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        // Only an agreement still counting its earlier hours shows them; the others have the Entitlements card.
        if (!AgreementEntitlementsDisplayDriver.IsLegacy(agreement))
        {
            return null;
        }

        var model = new AgreementHoursViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // The editor's rules, which the tools that change agreements without the editor apply too.
        AgreementEditorRules.ApplyHours(agreement, model.Kind, model.Hours, model.RoundingMinutes);

        return Edit(agreement, context);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(Agreement model, string htmlFieldPrefix)
        => Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? FieldPrefix : $"{htmlFieldPrefix}.{FieldPrefix}";
}
