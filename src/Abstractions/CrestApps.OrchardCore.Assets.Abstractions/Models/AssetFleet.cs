using CrestApps.OrchardCore.Addresses.Models;

namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// What the Fleet feature keeps about a vehicle, equipment or tool the business owns.
/// </summary>
public sealed class AssetFleet
{
    /// <summary>
    /// Gets or sets a value indicating whether it is booked for visits, with its own Equipment calendar that refuses double-booking.
    /// </summary>
    public bool Schedulable { get; set; }

    /// <summary>
    /// Gets or sets its Equipment calendar.
    /// </summary>
    public string CalendarId { get; set; }

    /// <summary>
    /// Gets or sets the registration plate.
    /// </summary>
    public string Plate { get; set; }

    /// <summary>
    /// Gets or sets the vehicle identification number.
    /// </summary>
    public string Vin { get; set; }

    /// <summary>
    /// Gets or sets what it carries, such as 2 people and 800 kg.
    /// </summary>
    public string Capacity { get; set; }

    /// <summary>
    /// Gets or sets the fuel type.
    /// </summary>
    public string FuelType { get; set; }

    /// <summary>
    /// Gets or sets where it is kept overnight.
    /// </summary>
    public Address HomeBase { get; set; }

    /// <summary>
    /// Gets or sets the worker who drives it by default.
    /// </summary>
    public string DefaultDriverWorkerId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it carries stock, kept at its own Inventory location.
    /// </summary>
    public bool CarriesStock { get; set; }

    /// <summary>
    /// Gets or sets its Inventory location.
    /// </summary>
    public string StockLocationId { get; set; }
}
