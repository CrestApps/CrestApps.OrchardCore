using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.Resources.ViewComponents;

/// <summary>
/// Renders a reusable searchable item selector.
/// </summary>
public sealed class ItemSelectorViewComponent : ViewComponent
{
    /// <summary>
    /// Renders the item selector with the provided configuration.
    /// </summary>
    /// <param name="id">The unique HTML identifier for the selector root.</param>
    /// <param name="inputName">The form field name used for the selected value or values.</param>
    /// <param name="endpoint">The search endpoint used to fetch items.</param>
    /// <param name="initialItemsJson">The JSON payload representing the initially selected items.</param>
    /// <param name="multiple">Whether multiple selection is enabled.</param>
    /// <param name="enableSearch">Whether the search box is shown.</param>
    /// <param name="enableSelectAll">Whether the select-all action is shown.</param>
    /// <param name="enableDeselectAll">Whether the deselect-all action is shown.</param>
    /// <param name="buttonText">The text shown on the toggle button.</param>
    /// <param name="searchPlaceholder">The search box placeholder text.</param>
    /// <param name="emptyResultsText">The text displayed when no items are available.</param>
    /// <param name="noSelectionText">The text displayed when no items are selected.</param>
    /// <param name="loadingText">The text displayed while loading items.</param>
    /// <param name="loadErrorText">The text displayed when items cannot be loaded.</param>
    /// <param name="resultsTextFormat">The status text format shown after a search, where {0} is replaced with the result count.</param>
    /// <param name="selectedItemsLabel">The label shown above the selected items list.</param>
    /// <param name="availableItemsLabel">The label shown above the available items list.</param>
    /// <param name="selectAllText">The label shown for the select-all action.</param>
    /// <param name="deselectAllText">The label shown for the deselect-all action.</param>
    /// <param name="searchButtonText">The label shown for the search button.</param>
    /// <param name="enableSearchButton">Whether a dedicated search button is shown next to the search input.</param>
    /// <param name="showSelectedItems">Whether the selected items list is shown below the toggle button.</param>
    /// <param name="closeOnSelect">Whether the dropdown closes after selecting an item.</param>
    /// <param name="searchDelay">The debounce delay, in milliseconds, used for search-as-you-type.</param>
    /// <param name="smallButton">Whether the toggle button uses the small button size. Pass <see langword="false"/> when the selector sits in a form row beside full-height inputs.</param>
    /// <param name="required">Whether a value must be chosen. A required single selector doesn't list its empty choice.</param>
    /// <param name="label">The name screen readers read. Pass it when no label on the page points to <paramref name="id"/>, such as in a table row.</param>
    /// <returns>The rendered selector view.</returns>
    public IViewComponentResult Invoke(
        string id,
        string inputName,
        string endpoint,
        string initialItemsJson = "[]",
        bool multiple = false,
        bool enableSearch = true,
        bool enableSelectAll = false,
        bool enableDeselectAll = true,
        string buttonText = null,
        string searchPlaceholder = null,
        string emptyResultsText = null,
        string noSelectionText = null,
        string loadingText = null,
        string loadErrorText = null,
        string resultsTextFormat = null,
        string selectedItemsLabel = null,
        string availableItemsLabel = null,
        string selectAllText = null,
        string deselectAllText = null,
        string searchButtonText = null,
        bool enableSearchButton = true,
        bool showSelectedItems = true,
        bool closeOnSelect = false,
        int searchDelay = 300,
        bool smallButton = true,
        bool required = false,
        string label = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(inputName);
        ArgumentException.ThrowIfNullOrEmpty(endpoint);

        if (string.IsNullOrWhiteSpace(initialItemsJson))
        {
            initialItemsJson = "[]";
        }

        // The script needs only where to search and how long to wait; everything shown is rendered on the select.
        var configurationJson = JsonSerializer.Serialize(new
        {
            endpoint,
            searchDelay = searchDelay < 0 ? 0 : searchDelay,
        });

        return View(new ItemSelectorViewModel
        {
            Id = id,
            InputName = inputName,
            Multiple = multiple,
            ActionsBox = multiple && enableSelectAll,
            ConfigurationJson = configurationJson,
            InitialItems = ReadInitialItems(initialItemsJson),
            ButtonText = buttonText ?? noSelectionText ?? (multiple ? "Select items" : "Select item"),
            SearchPlaceholder = enableSearch ? searchPlaceholder ?? "Search items" : null,
            EmptyResultsText = emptyResultsText ?? "No items found.",
            MenuHeader = buttonText,
            SmallButton = smallButton,
            Required = required,
            Label = label,
        });
    }

    // The saved values are the items the caller passes in; each counts as selected unless it says otherwise.
    private static List<ItemSelectorOption> ReadInitialItems(string initialItemsJson)
    {
        using var document = JsonDocument.Parse(initialItemsJson);

        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        static string Read(JsonElement item, string name)
            => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        static bool ReadFlag(JsonElement item, string name, bool missing)
            => item.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? value.GetBoolean()
                : missing;

        return document.RootElement.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Object && !string.IsNullOrEmpty(Read(item, "value")))
            .Select(item => new ItemSelectorOption
            {
                Value = Read(item, "value"),
                Text = Read(item, "text") ?? Read(item, "value"),
                SecondaryText = Read(item, "secondaryText"),
                Selected = ReadFlag(item, "selected", missing: true),
                IsEnabled = ReadFlag(item, "isEnabled", missing: true),
            })
            .ToList();
    }
}
