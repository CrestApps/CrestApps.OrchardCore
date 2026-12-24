namespace CrestApps.OrchardCore.Orders.Core.Services;

/// <summary>
/// What the store is doing to an order, for the handlers it reaches on the way: who is doing it, so a refund recorded when
/// the payment comes back says who gave it, and whether stock goes back.
/// </summary>
/// <remarks>
/// It is a singleton that follows the work rather than the service scope: a refund is recorded in a scope of its own, and
/// what an operation sets is gone when the operation returns.
/// </remarks>
public sealed class OrderOperationScope
{
    private readonly AsyncLocal<string> _actorName = new();
    private readonly AsyncLocal<bool> _restock = new();

    /// <summary>
    /// Gets or sets the name of who is acting on the order, or <see langword="null"/> when nobody is.
    /// </summary>
    public string ActorName
    {
        get => _actorName.Value;
        set => _actorName.Value = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether what the order sold goes back into stock once everything is refunded.
    /// </summary>
    public bool Restock
    {
        get => _restock.Value;
        set => _restock.Value = value;
    }
}
