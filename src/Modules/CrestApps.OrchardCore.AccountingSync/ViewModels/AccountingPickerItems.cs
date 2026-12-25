using System.Text.Json;

namespace CrestApps.OrchardCore.AccountingSync.ViewModels;

/// <summary>
/// The first choice of an item selector: the value a record already has.
/// </summary>
public static class AccountingPickerItems
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The item selector's initial items: the value, shown by its name when it has one, or nothing.
    /// </summary>
    /// <param name="value">The chosen value.</param>
    /// <param name="text">Its name, if known.</param>
    /// <returns>The items as JSON.</returns>
    public static string Json(string value, string text = null)
        => string.IsNullOrWhiteSpace(value)
            ? "[]"
            : JsonSerializer.Serialize(new[] { new { Value = value, Text = string.IsNullOrWhiteSpace(text) ? value : text, Selected = true } }, _options);
}
