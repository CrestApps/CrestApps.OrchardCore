using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>Starts when a mileage rate is added, changed or removed.</summary>
public sealed class MileageRateChangedEvent(IStringLocalizer<MileageRateChangedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(MileageRateChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Mileage Rate Changed"];
}
