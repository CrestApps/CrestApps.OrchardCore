using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products;

/// <summary>
/// Provides Products-module-specific constants for the currency management screens.
/// </summary>
public static class ProductsConstants
{
    /// <summary>
    /// The lock of the jobs that build product search records. Each replaces the record it found, so at the same time
    /// they would leave a product with two.
    /// </summary>
    internal const string SearchRecordJobsLock = "Products.SearchRecords";

    /// <summary>
    /// Contains recipe step names.
    /// </summary>
    public static class Recipes
    {
        /// <summary>
        /// The recipe step name used to import managed currencies.
        /// </summary>
        public const string Currencies = "Currencies";
    }

    /// <summary>
    /// Contains permissions exposed by the Products module.
    /// </summary>
    public static class Permissions
    {
        /// <summary>
        /// Gets the permission that allows administrators to manage currencies.
        /// </summary>
        public static readonly Permission ManageCurrencies = new(
            "ManageCurrencies",
            LocalizationSource.Create("Manage currencies", typeof(Permissions)));
    }
}
