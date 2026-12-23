using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Edits the Create Bank Debit Batch task.
/// </summary>
public sealed class CreateBankDebitBatchTaskDisplayDriver : ActivityDisplayDriver<CreateBankDebitBatchTask, CreateBankDebitBatchTaskViewModel>
{
    private static readonly LocalizationSource _fileSource = LocalizationSource.Create<CreateBankDebitBatchTaskDisplayDriver>("The bank file");

    private readonly INamedCatalog<AchOriginatorProfile> _originators;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreateBankDebitBatchTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="originators">The ACH originators.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CreateBankDebitBatchTaskDisplayDriver(INamedCatalog<AchOriginatorProfile> originators, IStringLocalizer<CreateBankDebitBatchTaskDisplayDriver> stringLocalizer)
    {
        _originators = originators;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(CreateBankDebitBatchTask activity, BuildEditorContext context)
        => Initialize<CreateBankDebitBatchTaskViewModel>($"{ActivityName}_Fields_Edit", async model =>
        {
            model.OriginatorId = activity.OriginatorId;
            model.OriginatorOptions =
            [
                new SelectListItem(S["Choose an ACH originator"], string.Empty),
                .. (await _originators.GetAllAsync())
                    .OrderBy(originator => originator.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(originator => new SelectListItem(originator.Name, originator.ItemId, originator.ItemId == activity.OriginatorId)),
            ];
        }).Location(l => l.Zone("Content", "1").Card(_fileSource, "10"));

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(CreateBankDebitBatchTask activity, UpdateEditorContext context)
    {
        var model = new CreateBankDebitBatchTaskViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrEmpty(model.OriginatorId))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.OriginatorId), S["Choose the ACH originator that collects the money."]);
        }

        activity.OriginatorId = model.OriginatorId;

        return Edit(activity, context);
    }
}
