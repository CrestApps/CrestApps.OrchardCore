namespace CrestApps.OrchardCore.Agreements.Invoicing;

/// <summary>
/// The constants of the Agreement Billing module.
/// </summary>
public static class AgreementInvoicingConstants
{
    /// <summary>
    /// The group of the billing settings, under <b>Settings &gt; Agreements &gt; Billing</b>.
    /// </summary>
    public const string SettingsGroupId = "agreement-billing";

    /// <summary>
    /// The name recurring plans give as their source, so each run bills what the agreement asks for at that moment.
    /// </summary>
    public const string PlanSource = "Agreement";

    /// <summary>
    /// The source type of the invoices made for one-off charges of an agreement, whose source id is the agreement.
    /// </summary>
    public const string InvoiceSourceType = "Agreement";

    /// <summary>
    /// The feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Agreement Billing.
        /// </summary>
        public const string Area = "CrestApps.OrchardCore.Agreements.Invoicing";
    }
}
