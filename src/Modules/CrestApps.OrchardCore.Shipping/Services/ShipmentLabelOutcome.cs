namespace CrestApps.OrchardCore.Shipping.Services;

/// <summary>
/// What became of a shipment once its label was bought.
/// </summary>
public enum ShipmentLabelOutcome
{
    /// <summary>
    /// The label is paid for, but couldn't be saved on the shipment: its tracking number has to be entered by hand.
    /// </summary>
    NotSaved = 0,

    /// <summary>
    /// The label and its tracking are on the shipment, which couldn't be marked shipped.
    /// </summary>
    NotShipped = 1,

    /// <summary>
    /// The label and its tracking are on the shipment, which is on its way.
    /// </summary>
    Shipped = 2,

    /// <summary>
    /// The shipment left while its label was being bought. The label is kept on it, and it keeps the tracking it left with.
    /// </summary>
    AlreadyLeft = 3,
}
