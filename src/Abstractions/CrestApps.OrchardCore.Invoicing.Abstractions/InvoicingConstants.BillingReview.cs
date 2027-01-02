namespace CrestApps.OrchardCore.Invoicing;

static partial class InvoicingConstants
{
    /// <summary>
    /// The names billing review uses.
    /// </summary>
    public static class BillingReview
    {
        /// <summary>
        /// The source type of a draft invoice billing review made; its source id is the group's key.
        /// </summary>
        public const string InvoiceSourceType = "BillingReview";

        /// <summary>
        /// The name of the built-in grouping policy that puts all of a customer's items in a currency on one invoice.
        /// </summary>
        public const string CombinedPolicy = "Combined";

        /// <summary>
        /// The name of the built-in grouping policy that invoices the items of each subject (such as a ticket) apart.
        /// </summary>
        public const string SubjectPolicy = "Subject";

        /// <summary>
        /// The recipe step and deployment step of the posting rules.
        /// </summary>
        public const string PostingRulesStep = "BillingPostingRules";

        /// <summary>
        /// The record kind of a billable item, for links, workflows and data sets.
        /// </summary>
        public const string BillableItemKind = "BillableItem";
    }
}
