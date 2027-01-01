using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Texts and addresses as TaxBandits takes them.
/// </summary>
internal static class TaxBanditsText
{
    /// <summary>
    /// Trims a text to the longest the field takes.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="length">The longest it may be.</param>
    /// <returns>The text, or <see langword="null"/> when there is none.</returns>
    public static string Fit(string value, int length)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var text && text.Length > length ? text[..length].TrimEnd() : text;

    /// <summary>
    /// Gets the digits of a text.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The digits.</returns>
    public static string Digits(string value)
        => new([.. (value ?? string.Empty).Where(char.IsAsciiDigit)]);

    /// <summary>
    /// Gets whether an address is complete and in the United States.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsComplete(Address address)
        => address is not null
            && (string.IsNullOrWhiteSpace(address.Country) || string.Equals(address.Country.Trim(), UnitedStatesTaxForms.Jurisdiction, StringComparison.OrdinalIgnoreCase))
            && !string.IsNullOrWhiteSpace(address.AddressLine1)
            && !string.IsNullOrWhiteSpace(address.City)
            && State(address) is { Length: 2 }
            && Digits(address.PostalCode).Length is 5 or 9;

    /// <summary>
    /// Writes an address in the United States.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The address.</returns>
    public static JsonObject Address(Address address)
        => new()
        {
            ["Address1"] = Fit(address?.AddressLine1, 46),
            ["Address2"] = Fit(address?.AddressLine2, 46),
            ["City"] = Fit(address?.City, 50),
            ["State"] = State(address),
            ["ZipCd"] = address?.PostalCode?.Trim(),
        };

    private static string State(Address address)
        => address?.Region?.Trim().ToUpperInvariant() is var state && state?.StartsWith("US-", StringComparison.Ordinal) == true ? state[3..] : state;
}
