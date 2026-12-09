using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.ViewModels;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Shipping.Services;

/// <summary>
/// The rules of a shipping method's editor, for the admin page's drivers and the AI tools alike: the fields every method
/// has, and the settings each rate provider keeps on it. Each method checks what the editor posted, reports each problem
/// as a field and a message, and returns what is stored.
/// </summary>
internal sealed class ShippingMethodRules
{
    /// <summary>
    /// The highest class surcharge a method takes.
    /// </summary>
    public const decimal MaxAmount = 1_000_000;

    private const int MaxPostalCodes = 1000;
    private const int MaxCarriers = 20;

    internal readonly IStringLocalizer S;

    public ShippingMethodRules(IStringLocalizer<ShippingMethodRules> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Copies the fields every method has onto the method: name, description, enabled, position, currency, tax category
    /// and the surcharges by shipping class (a surcharge of 0 or none is left out).
    /// </summary>
    /// <param name="model">The posted fields.</param>
    /// <param name="method">The method.</param>
    /// <returns>The problems, as field names and messages.</returns>
    public IReadOnlyList<(string Field, string Message)> ApplyGeneral(ShippingMethodViewModel model, ShippingMethod method)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(method);

        var errors = new List<(string, string)>();

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            errors.Add((nameof(model.Name), S["Enter the name buyers see, such as Standard."]));
        }

        method.Name = model.Name?.Trim();
        method.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        method.Enabled = model.Enabled;
        method.Position = model.Position;
        method.Currency = string.IsNullOrWhiteSpace(model.Currency) ? null : model.Currency.Trim().ToUpperInvariant();
        method.TaxCategoryCode = string.IsNullOrWhiteSpace(model.TaxCategoryCode) ? null : model.TaxCategoryCode.Trim();
        method.ClassSurcharges = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        foreach (var surcharge in model.Surcharges ?? [])
        {
            if (string.IsNullOrWhiteSpace(surcharge.ShippingClass) || surcharge.Amount is not { } amount || amount == 0)
            {
                continue;
            }

            if (amount is < 0 or > MaxAmount)
            {
                errors.Add((nameof(model.Surcharges), S["Enter surcharges from 0 to {0}.", MaxAmount]));

                continue;
            }

            method.ClassSurcharges[surcharge.ShippingClass.Trim()] = amount;
        }

        return errors;
    }

    /// <summary>
    /// Builds a flat rate method's settings.
    /// </summary>
    /// <param name="model">The posted settings.</param>
    /// <param name="errors">The problems found.</param>
    /// <returns>The settings to store.</returns>
    public FlatRateSettings BuildFlatRate(FlatRateSettingsViewModel model, List<(string Field, string Message)> errors)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(errors);

        if (model.Amount < 0 || model.PerItemAmount < 0)
        {
            errors.Add((nameof(model.Amount), S["Amounts can't be negative."]));
        }

        return new FlatRateSettings { Amount = model.Amount, PerItemAmount = model.PerItemAmount };
    }

    /// <summary>
    /// Builds a table rate method's settings; rows with no starting value or no amount are left out.
    /// </summary>
    /// <param name="model">The posted settings.</param>
    /// <param name="errors">The problems found.</param>
    /// <returns>The settings to store.</returns>
    public TableRateSettings BuildTableRate(TableRateSettingsViewModel model, List<(string Field, string Message)> errors)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(errors);

        var rows = (model.Rows ?? [])
            .Where(row => row.From.HasValue && row.Amount.HasValue)
            .Select(row => new TableRateRow { From = row.From.Value, Amount = row.Amount.Value })
            .ToList();

        if (rows.Any(row => row.From < 0 || row.Amount < 0))
        {
            errors.Add((nameof(model.Rows), S["Values and amounts can't be negative."]));
        }
        else if (rows.GroupBy(row => row.From).Any(group => group.Count() > 1))
        {
            errors.Add((nameof(model.Rows), S["Each row needs its own starting value."]));
        }
        else if (rows.Count == 0)
        {
            errors.Add((nameof(model.Rows), S["Add at least one row, such as from 0."]));
        }

        if (model.Maximum is < 0)
        {
            errors.Add((nameof(model.Maximum), S["The limit can't be negative."]));
        }

        return new TableRateSettings
        {
            Basis = Enum.IsDefined(model.Basis) ? model.Basis : TableRateBasis.Weight,
            Maximum = model.Maximum,
            Rows = [.. rows.OrderBy(row => row.From)],
        };
    }

    /// <summary>
    /// Builds a free shipping method's settings.
    /// </summary>
    /// <param name="model">The posted settings.</param>
    /// <param name="errors">The problems found.</param>
    /// <returns>The settings to store.</returns>
    public FreeShippingSettings BuildFreeShipping(FreeShippingSettingsViewModel model, List<(string Field, string Message)> errors)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(errors);

        if (model.MinimumSubtotal < 0)
        {
            errors.Add((nameof(model.MinimumSubtotal), S["The subtotal can't be negative."]));
        }

        return new FreeShippingSettings { MinimumSubtotal = model.MinimumSubtotal };
    }

    /// <summary>
    /// Builds a local delivery method's settings.
    /// </summary>
    /// <param name="model">The posted settings.</param>
    /// <param name="errors">The problems found.</param>
    /// <returns>The settings to store.</returns>
    public LocalDeliverySettings BuildLocalDelivery(LocalDeliverySettingsViewModel model, List<(string Field, string Message)> errors)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(errors);

        var postalCodes = ParsePostalCodes(model.PostalCodes);

        if (postalCodes.Count == 0)
        {
            errors.Add((nameof(model.PostalCodes), S["Enter the postal codes you deliver to."]));
        }

        if (model.Amount < 0 || model.FreeFromSubtotal < 0 || model.MinimumSubtotal < 0)
        {
            errors.Add((nameof(model.Amount), S["Amounts can't be negative."]));
        }

        return new LocalDeliverySettings
        {
            PostalCodes = postalCodes,
            Amount = model.Amount,
            FreeFromSubtotal = model.FreeFromSubtotal,
            MinimumSubtotal = model.MinimumSubtotal,
        };
    }

    /// <summary>
    /// Builds a carrier rate method's settings.
    /// </summary>
    /// <param name="model">The posted settings.</param>
    /// <param name="errors">The problems found.</param>
    /// <returns>The settings to store.</returns>
    public CarrierRateSettings BuildCarrierRate(CarrierRateSettingsViewModel model, List<(string Field, string Message)> errors)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(errors);

        if (model.MarkupAmount < 0 || model.FallbackAmount < 0 || model.MaxRates < 0)
        {
            errors.Add((nameof(model.MarkupAmount), S["Amounts can't be negative."]));
        }

        return new CarrierRateSettings
        {
            Carriers = (model.Carriers ?? string.Empty)
                .Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxCarriers)
                .ToList(),
            MaxRates = Math.Max(0, model.MaxRates),
            MarkupPercent = model.MarkupPercent,
            MarkupAmount = Math.Max(0, model.MarkupAmount),
            FallbackAmount = model.FallbackAmount is >= 0 ? model.FallbackAmount : null,
        };
    }

    /// <summary>
    /// Reads the postal codes of a local delivery method: one or more per line, separated by commas; a trailing * covers
    /// every code starting with what's before it.
    /// </summary>
    /// <param name="text">The codes as typed.</param>
    /// <returns>The codes, without repeats, at most 1000.</returns>
    public static List<string> ParsePostalCodes(string text)
        => (text ?? string.Empty)
            .Split(['\r', '\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(code => code != "*")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxPostalCodes)
            .ToList();
}
