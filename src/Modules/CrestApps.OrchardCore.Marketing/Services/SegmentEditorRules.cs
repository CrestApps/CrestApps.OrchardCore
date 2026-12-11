using System.Globalization;
using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.ViewModels;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Marketing.Services;

/// <summary>
/// The rules of a segment that the segment editor checks, for the admin page and the AI record tools alike: a name, counts
/// and days that are not negative, amounts of zero or more and a two-letter country or none.
/// </summary>
internal sealed class SegmentEditorRules
{
    private const int MaxDays = 36_500;

    internal readonly IStringLocalizer S;

    public SegmentEditorRules(IStringLocalizer<SegmentEditorRules> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks the values of a segment's editor.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <returns>The field names and messages of the values that are not valid.</returns>
    public IReadOnlyList<(string Field, string Message)> Validate(SegmentEditViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<(string, string)>();

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            errors.Add((nameof(model.Name), S["Name the segment, such as Lapsed buyers."]));
        }

        if (!TryParseAmount(model.MinSpent, out _))
        {
            errors.Add((nameof(model.MinSpent), S["Enter an amount, such as 100, or leave it blank."]));
        }

        if (!TryParseAmount(model.MaxSpent, out _))
        {
            errors.Add((nameof(model.MaxSpent), S["Enter an amount, such as 100, or leave it blank."]));
        }

        if (model.MinOrders is < 0 || model.MaxOrders is < 0 || model.LastOrderAtLeastDaysAgo is < 0 or > MaxDays ||
            model.LastOrderWithinDays is < 0 or > MaxDays || model.FirstOrderWithinDays is < 0 or > MaxDays)
        {
            errors.Add((string.Empty, S["Counts and days can't be negative."]));
        }

        if (!string.IsNullOrWhiteSpace(model.Country) && !CountryCodeUtility.IsCountryCode(model.Country.Trim()))
        {
            errors.Add((nameof(model.Country), S["Enter the country's two-letter code, such as DE, or leave it blank."]));
        }

        return errors;
    }

    /// <summary>
    /// Copies the values of a segment's editor onto the segment, trimmed and upper-cased as they are stored. An amount
    /// that is not a number is left out.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="segment">The segment.</param>
    public static void Apply(SegmentEditViewModel model, Segment segment)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(segment);

        _ = TryParseAmount(model.MinSpent, out var minSpent);
        _ = TryParseAmount(model.MaxSpent, out var maxSpent);

        segment.Name = model.Name?.Trim();
        segment.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        segment.Rules = new SegmentRules
        {
            MinOrders = model.MinOrders,
            MaxOrders = model.MaxOrders,
            MinSpent = minSpent,
            MaxSpent = maxSpent,
            LastOrderAtLeastDaysAgo = model.LastOrderAtLeastDaysAgo,
            LastOrderWithinDays = model.LastOrderWithinDays,
            FirstOrderWithinDays = model.FirstOrderWithinDays,
            Country = string.IsNullOrWhiteSpace(model.Country) ? null : model.Country.Trim().ToUpperInvariant(),
        };
    }

    /// <summary>
    /// Copies a segment onto the values of its editor, the amounts written in the invariant culture as the page posts them.
    /// </summary>
    /// <param name="segment">The segment.</param>
    /// <param name="model">The values.</param>
    public static void Populate(Segment segment, SegmentEditViewModel model)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(model);

        var rules = segment.Rules ?? new SegmentRules();

        model.ItemId = segment.ItemId;
        model.Name = segment.Name;
        model.Description = segment.Description;
        model.MinOrders = rules.MinOrders;
        model.MaxOrders = rules.MaxOrders;
        model.MinSpent = rules.MinSpent?.ToString(CultureInfo.InvariantCulture);
        model.MaxSpent = rules.MaxSpent?.ToString(CultureInfo.InvariantCulture);
        model.LastOrderAtLeastDaysAgo = rules.LastOrderAtLeastDaysAgo;
        model.LastOrderWithinDays = rules.LastOrderWithinDays;
        model.FirstOrderWithinDays = rules.FirstOrderWithinDays;
        model.Country = rules.Country;
    }

    // Amounts are typed in the invariant culture, as the number field sends them; blank is none.
    private static bool TryParseAmount(string value, out decimal? amount)
    {
        amount = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (decimal.TryParse(value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0m)
        {
            amount = parsed;

            return true;
        }

        return false;
    }
}
