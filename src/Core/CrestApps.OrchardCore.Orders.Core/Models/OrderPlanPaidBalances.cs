namespace CrestApps.OrchardCore.Orders.Core.Models;

/// <summary>
/// The balances of an order paid later that the customer chose to pay in installments, and whose installment plan was
/// paid in full. Such a balance was canceled when the plan replaced it, so its own status never says it was paid; kept
/// on the order (<see cref="Order"/> properties), it counts as paid when another balance of the same purchase releases
/// the order.
/// </summary>
public sealed class OrderPlanPaidBalances
{
    /// <summary>
    /// Gets the ids of the replaced balances (transactions).
    /// </summary>
    public List<string> TransactionIds { get; init; } = [];
}
