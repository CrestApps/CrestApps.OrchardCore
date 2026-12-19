using CrestApps.Core;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Changes.Approvals;

/// <summary>
/// The Change Conditions card of the editor of a Change approval policy: the change types and risks the policy serves,
/// so a CAB's policy is chosen by the change's type and risk.
/// </summary>
internal sealed class ChangePolicyConditionsDisplayDriver : DisplayDriver<ApprovalPolicy>
{
    private static readonly LocalizationSource _changeConditionsSource = LocalizationSource.Create<ChangePolicyConditionsDisplayDriver>("Change conditions");

    internal readonly IStringLocalizer S;

    public ChangePolicyConditionsDisplayDriver(IStringLocalizer<ChangePolicyConditionsDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override bool CanHandleModel(ApprovalPolicy policy)
        => string.Equals(policy?.Type, TicketsCmdbConstants.Changes.ApprovalType, StringComparison.OrdinalIgnoreCase);

    public override IDisplayResult Edit(ApprovalPolicy policy, BuildEditorContext context)
        => Initialize<ChangePolicyConditionsViewModel>("ChangePolicyConditions_Edit", model =>
        {
            var conditions = policy.GetOrCreate<ChangePolicyConditions>();

            model.ChangeTypes = [.. conditions.ChangeTypes ?? []];
            model.Risks = [.. conditions.Risks ?? []];
        }).Location(l => l.Zone("Content", "2").Card(_changeConditionsSource, "35"));

    public override async Task<IDisplayResult> UpdateAsync(ApprovalPolicy policy, UpdateEditorContext context)
    {
        var model = new ChangePolicyConditionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        policy.Put(new ChangePolicyConditions
        {
            ChangeTypes = [.. (model.ChangeTypes ?? []).Distinct()],
            Risks = [.. (model.Risks ?? []).Distinct()],
        });

        return Edit(policy, context);
    }
}

/// <summary>
/// The Change Conditions card of a Change approval policy.
/// </summary>
public class ChangePolicyConditionsViewModel
{
    /// <summary>
    /// Gets or sets the change types the policy serves; none serves every type.
    /// </summary>
    public List<ChangeType> ChangeTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the risks the policy serves; none serves every risk.
    /// </summary>
    public List<ChangeRisk> Risks { get; set; } = [];
}
