using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Expenses.Billing;

/// <summary>
/// The Expenses card of an agreement's editor: whether expenses charged to it are billed to its account, and the percent
/// added to their cost, kept on the agreement as its <see cref="AgreementExpenseTerms"/>.
/// </summary>
internal sealed class AgreementExpenseTermsDisplayDriver : DisplayDriver<Agreement>
{
    private static readonly LocalizationSource _expensesSource = LocalizationSource.Create<AgreementExpenseTermsDisplayDriver>("Expenses");

    internal readonly IStringLocalizer S;

    public AgreementExpenseTermsDisplayDriver(IStringLocalizer<AgreementExpenseTermsDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
        => Initialize<AgreementExpenseTermsViewModel>("AgreementExpenseTerms_Edit", model =>
        {
            var terms = agreement.TryGet<AgreementExpenseTerms>(out var kept) && kept is not null ? kept : new AgreementExpenseTerms();

            model.Billable = terms.Billable;
            model.MarkupPercent = terms.MarkupPercent;
            model.FixedPrice = string.Equals(agreement.Kind, AgreementKinds.FixedPrice, StringComparison.Ordinal);
        }).Location(l => l.Zone("Content", "4").Card(_expensesSource, "45"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        var model = new AgreementExpenseTermsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.MarkupPercent < 0 || model.MarkupPercent > 1000)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MarkupPercent), S["The expense markup must be between 0 and 1000 percent."]);
        }
        else
        {
            agreement.Put(new AgreementExpenseTerms { Billable = model.Billable, MarkupPercent = model.MarkupPercent });
        }

        return Edit(agreement, context);
    }
}
