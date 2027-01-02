using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Starts <see cref="MileageRateChangedEvent"/> when a mileage rate is added, changed or removed.
/// </summary>
internal sealed class MileageRateWorkflowHandler : CatalogEntryHandlerBase<MileageRate>
{
    public override Task CreatedAsync(CreatedContext<MileageRate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<MileageRate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<MileageRate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(MileageRate rate, string change)
    {
        ExpensesWorkflowTrigger.Trigger(nameof(MileageRateChangedEvent), new Dictionary<string, object>
        {
            ["MileageRateId"] = rate.ItemId,
            ["Name"] = rate.Name,
            ["EffectiveFrom"] = rate.EffectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["RatePerUnit"] = rate.RatePerUnit,
            ["Unit"] = rate.Unit,
            ["Currency"] = rate.Currency,
            ["Change"] = change,
        }, rate.ItemId);

        return Task.CompletedTask;
    }
}
