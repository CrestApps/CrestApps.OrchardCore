using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.ViewModels;

namespace CrestApps.OrchardCore.Products.Services;

/// <summary>
/// The Product part editor's rules for a product's buying limits, volume and role discounts, add-ons and external link,
/// and how it stores them. The editor (<c>ProductPartDisplayDriver</c>) and the catalog AI tools both use them, so a
/// product changed from the chat is checked and stored exactly as one saved on its page.
/// </summary>
internal static class ProductPartRules
{
    /// <summary>
    /// The highest percentage a discount takes off.
    /// </summary>
    public const decimal MaxPercentOff = 100m;

    /// <summary>
    /// Checks the fewest and most units a cart can hold of a product, and its pack size.
    /// </summary>
    /// <param name="minQuantity">The fewest units, or <see langword="null"/>.</param>
    /// <param name="maxQuantity">The most units, or <see langword="null"/>.</param>
    /// <param name="quantityStep">The pack size, or <see langword="null"/>.</param>
    /// <returns>The problem, or <see langword="null"/> when the limits can be saved.</returns>
    public static ProductQuantityProblem? CheckQuantities(int? minQuantity, int? maxQuantity, int? quantityStep)
    {
        if (minQuantity < 1 || maxQuantity < 1 || quantityStep < 1)
        {
            return ProductQuantityProblem.BelowOne;
        }

        if (minQuantity.HasValue && maxQuantity.HasValue && maxQuantity < minQuantity)
        {
            return ProductQuantityProblem.MostBelowLeast;
        }

        return null;
    }

    /// <summary>
    /// Stores the buying limits as the editor does: a least of one and a pack size of one are no limit.
    /// </summary>
    /// <param name="part">The product.</param>
    /// <param name="minQuantity">The fewest units, or <see langword="null"/>.</param>
    /// <param name="maxQuantity">The most units, or <see langword="null"/>.</param>
    /// <param name="quantityStep">The pack size, or <see langword="null"/>.</param>
    public static void ApplyQuantities(ProductPart part, int? minQuantity, int? maxQuantity, int? quantityStep)
    {
        ArgumentNullException.ThrowIfNull(part);

        part.MinQuantity = minQuantity is > 1 ? minQuantity : null;
        part.MaxQuantity = maxQuantity;
        part.QuantityStep = quantityStep is > 1 ? quantityStep : null;
    }

    /// <summary>
    /// Checks the volume discount rows that are filled in: each needs a quantity of 2 or more and a percentage above 0
    /// and up to 100. Empty rows are ignored.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns><see langword="true"/> when every filled-in row is valid.</returns>
    public static bool ArePriceTiersValid(IEnumerable<ProductPriceTierViewModel> rows)
        => FilledIn(rows).All(IsValid);

    /// <summary>
    /// Stores the volume discounts as the editor does: the valid rows, one per quantity (the largest discount wins),
    /// ordered by quantity.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The volume discounts to store.</returns>
    public static List<ProductPriceTier> NormalizePriceTiers(IEnumerable<ProductPriceTierViewModel> rows)
        => [.. FilledIn(rows)
            .Where(IsValid)
            .GroupBy(tier => tier.MinQuantity.Value)
            .Select(group => new ProductPriceTier { MinQuantity = group.Key, PercentOff = group.Max(tier => tier.PercentOff.Value) })
            .OrderBy(tier => tier.MinQuantity)];

    /// <summary>
    /// Checks the role discount rows that are filled in: each needs a role and a percentage above 0 and up to 100.
    /// Empty rows are ignored.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns><see langword="true"/> when every filled-in row is valid.</returns>
    public static bool AreRoleDiscountsValid(IEnumerable<ProductRoleDiscountViewModel> rows)
        => FilledIn(rows).All(IsValid);

    /// <summary>
    /// Stores the role discounts as the editor does: the valid rows, one per role (the largest discount wins).
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The role discounts to store.</returns>
    public static List<ProductRoleDiscount> NormalizeRoleDiscounts(IEnumerable<ProductRoleDiscountViewModel> rows)
        => [.. FilledIn(rows)
            .Where(IsValid)
            .GroupBy(entry => entry.Role, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ProductRoleDiscount { Role = group.Key, PercentOff = group.Max(entry => entry.PercentOff.Value) })];

    /// <summary>
    /// Checks the add-on rows that have a label: none may cost less than zero. A row without a label is an empty one.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns><see langword="true"/> when no add-on costs less than zero.</returns>
    public static bool AreAddOnsValid(IEnumerable<ProductAddOnViewModel> rows)
        => !Labeled(rows).Any(addOn => addOn.Price < 0);

    /// <summary>
    /// Stores the add-ons as the editor does: the rows with a label, each keeping its id so carts holding it still match
    /// (a new one gets a new id), its price at zero or more and, for a percentage of the price, at most 100.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="newId">Makes the id of a new add-on.</param>
    /// <returns>The add-ons to store.</returns>
    public static List<ProductAddOn> NormalizeAddOns(IEnumerable<ProductAddOnViewModel> rows, Func<string> newId)
    {
        ArgumentNullException.ThrowIfNull(newId);

        return [.. Labeled(rows).Select(addOn => new ProductAddOn
        {
            AddOnId = string.IsNullOrEmpty(addOn.AddOnId) ? newId() : addOn.AddOnId,
            Label = addOn.Label.Trim(),
            Kind = Enum.IsDefined(addOn.Kind) ? addOn.Kind : ProductAddOnKind.Text,
            Price = Math.Max(0m, addOn.PriceBasis == ProductAddOnPriceBasis.PercentOfPrice ? Math.Min(MaxPercentOff, addOn.Price ?? 0m) : addOn.Price ?? 0m),
            PriceBasis = Enum.IsDefined(addOn.PriceBasis) ? addOn.PriceBasis : ProductAddOnPriceBasis.PerUnit,
            Required = addOn.Required,
        })];
    }

    /// <summary>
    /// Checks the address an external product is bought at: empty, or a full http or https address.
    /// </summary>
    /// <param name="externalUrl">The address.</param>
    /// <returns><see langword="true"/> when it can be saved.</returns>
    public static bool IsExternalUrlValid(string externalUrl)
    {
        var url = externalUrl?.Trim();

        return string.IsNullOrEmpty(url) ||
            (Uri.TryCreate(url, UriKind.Absolute, out var external) && (external.Scheme == Uri.UriSchemeHttps || external.Scheme == Uri.UriSchemeHttp));
    }

    /// <summary>
    /// Stores an external product's address and the label of its link as the editor does: trimmed, and empty as none.
    /// </summary>
    /// <param name="part">The product.</param>
    /// <param name="externalUrl">The address.</param>
    /// <param name="buttonText">The label of the link.</param>
    public static void ApplyExternalLink(ProductPart part, string externalUrl, string buttonText)
    {
        ArgumentNullException.ThrowIfNull(part);

        var url = externalUrl?.Trim();

        part.ExternalUrl = string.IsNullOrEmpty(url) ? null : url;
        part.ExternalButtonText = string.IsNullOrWhiteSpace(buttonText) ? null : buttonText.Trim();
    }

    private static IEnumerable<ProductPriceTierViewModel> FilledIn(IEnumerable<ProductPriceTierViewModel> rows)
        => (rows ?? []).Where(tier => tier is not null && (tier.MinQuantity.HasValue || tier.PercentOff.HasValue));

    private static IEnumerable<ProductRoleDiscountViewModel> FilledIn(IEnumerable<ProductRoleDiscountViewModel> rows)
        => (rows ?? []).Where(entry => entry is not null && (!string.IsNullOrEmpty(entry.Role) || entry.PercentOff.HasValue));

    private static IEnumerable<ProductAddOnViewModel> Labeled(IEnumerable<ProductAddOnViewModel> rows)
        => (rows ?? []).Where(addOn => addOn is not null && !string.IsNullOrWhiteSpace(addOn.Label));

    private static bool IsValid(ProductPriceTierViewModel tier)
        => tier.MinQuantity > 1 && tier.PercentOff is > 0 and <= MaxPercentOff;

    private static bool IsValid(ProductRoleDiscountViewModel entry)
        => !string.IsNullOrEmpty(entry.Role) && entry.PercentOff is > 0 and <= MaxPercentOff;
}

/// <summary>
/// What is wrong with a product's buying limits.
/// </summary>
internal enum ProductQuantityProblem
{
    /// <summary>
    /// A limit is below one.
    /// </summary>
    BelowOne,

    /// <summary>
    /// The most a buyer can buy is less than the least.
    /// </summary>
    MostBelowLeast,
}
