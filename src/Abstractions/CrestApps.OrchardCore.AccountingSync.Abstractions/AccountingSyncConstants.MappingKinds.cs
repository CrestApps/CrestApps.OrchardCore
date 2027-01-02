namespace CrestApps.OrchardCore.AccountingSync;

static partial class AccountingSyncConstants
{
    /// <summary>
    /// The kinds of mappings: which kind of the site's records a mapping links to the accounting package.
    /// </summary>
    public static class MappingKinds
    {
        /// <summary>
        /// A customer: the party an invoice is billed to (<c>Account:{id}</c>).
        /// </summary>
        public const string Customer = "Customer";

        /// <summary>
        /// An item: a product (by id), or a kind of line (<c>kind:{DocumentLineKind}</c>).
        /// </summary>
        public const string Item = "Item";

        /// <summary>
        /// A tax code: a tax category code of the site.
        /// </summary>
        public const string TaxCode = "TaxCode";
    }
}
