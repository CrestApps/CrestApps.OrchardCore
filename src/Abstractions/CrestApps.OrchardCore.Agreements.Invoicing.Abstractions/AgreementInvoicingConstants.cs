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
    /// What the key of a milestone's charge begins with, before the milestone's id. The lines of the invoices have the
    /// source <c>Agreement</c> with the source id <c>{agreement}|{key}</c>.
    /// </summary>
    public const string MilestoneKeyPrefix = "milestone:";

    /// <summary>
    /// The name of the estimate conversion target that makes a draft agreement of a section. The one that makes the
    /// agreement of a signed proposal is <c>Agreement</c>.
    /// </summary>
    public const string DraftAgreementTarget = "DraftAgreement";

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
