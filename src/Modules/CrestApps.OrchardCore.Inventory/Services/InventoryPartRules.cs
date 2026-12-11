namespace CrestApps.OrchardCore.Inventory.Services;

/// <summary>
/// The rules of a product's Inventory part, shared by the part's editor (<c>InventoryPartDisplayDriver</c>) and
/// <c>setProductStockTracking</c>: the low-stock threshold can't be negative, and a release date is a day, kept as noon
/// UTC on it so it reads as the same day in any time zone the store or its buyers are in.
/// </summary>
internal static class InventoryPartRules
{
    /// <summary>
    /// Gets whether a low-stock threshold is allowed: none (the site's default), or zero or more.
    /// </summary>
    /// <param name="value">The threshold.</param>
    public static bool IsThreshold(int? value)
        => value is null or >= 0;

    /// <summary>
    /// Turns a release day into the time it is stored as: noon UTC on that day.
    /// </summary>
    /// <param name="date">The day, or <see langword="null"/> for none.</param>
    public static DateTime? ToStoredReleaseDate(DateTime? date)
        => date is { } day ? DateTime.SpecifyKind(day.Date.AddHours(12), DateTimeKind.Utc) : null;

    /// <summary>
    /// Turns a stored release date back into its day.
    /// </summary>
    /// <param name="stored">The stored time, or <see langword="null"/>.</param>
    public static DateTime? ToReleaseDay(DateTime? stored)
        => stored?.Date;
}
