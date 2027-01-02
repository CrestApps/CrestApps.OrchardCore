namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class MileageRateChangedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(MileageRateChangedEvent);

    protected override string DisplayText => "Mileage Rate Changed";

    protected override string Description => "Starts when a mileage rate is added, changed or removed. Input: MileageRateId, Name, EffectiveFrom, RatePerUnit, Unit, Currency and Change (Created, Updated or Deleted).";
}
