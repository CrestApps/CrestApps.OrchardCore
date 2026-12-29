using CrestApps.Core.Security;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Invoicing.Recipes;

/// <summary>
/// Describes the members of the invoicing documents to CrestApps Recipes: invoices, credit notes, estimates and recurring
/// plans.
/// </summary>
internal static class InvoicingDocumentSchema
{
    /// <summary>
    /// Gets the members every document has: the parties, the lines, charges, taxes and totals, the dates and the texts. The id and the number, which each step describes itself, are left out.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema)[] GetDocumentMembers()
        => [
            (nameof(InvoicingDocument.BillTo), Record(
                "The party the document is billed to, with its billing details frozen at issue.",
                (nameof(DocumentParty.Party), Party("The party, such as an account, a customer or a user.")),
                (nameof(DocumentParty.Contact), Record(
                    "The name, e-mail address, phone and billing address the document is sent to.",
                    (nameof(ContactInfo.Name), Text("The name, such as a person's full name or a company's name.")),
                    (nameof(ContactInfo.Email), Text("The e-mail address.")),
                    (nameof(ContactInfo.Phone), Text("The phone number, in E.164 form, so it matches the CRM, the do-not-call lists and caller ID.")),
                    (nameof(ContactInfo.Address), PostalAddress("The postal address, or null.")))),
                (nameof(DocumentParty.ContactOnlyReceives), Flag("Whether the contact only receives the document and doesn't answer for paying it, such as who asked for a job an account pays for. The payer's own billing contacts are asked to pay it.")),
                (nameof(DocumentParty.ShippingAddress), PostalAddress("Where goods are delivered, when it differs from the billing address.")),
                (nameof(DocumentParty.TaxId), Text("The party's tax number, such as a VAT number.")),
                (nameof(DocumentParty.TaxTreatment), Choice<TaxTreatment>("How tax applies to the party: taxable, exempt, zero rated, reverse charged or out of scope.")),
                (nameof(DocumentParty.ExemptionReason), Text("Why no tax is charged, printed on the document when the treatment is not taxable.")),
                (nameof(DocumentParty.CopyTo), TextList("Other e-mail addresses that get a copy of the documents.")))),
            (nameof(InvoicingDocument.Issuer), Record(
                "The business that issues the document, copied at issue.",
                (nameof(DocumentIssuer.Name), Text("The business name.")),
                (nameof(DocumentIssuer.Address), PostalAddress("The business address.")),
                (nameof(DocumentIssuer.TaxId), Text("The business's tax number.")),
                (nameof(DocumentIssuer.Email), Text("The e-mail address customers write to.")),
                (nameof(DocumentIssuer.Phone), Text("The phone number customers call, as it is printed.")),
                (nameof(DocumentIssuer.Website), Text("The business's website.")),
                (nameof(DocumentIssuer.LogoUrl), Text("The address of the logo printed on the document.")))),
            (nameof(InvoicingDocument.Currency), Text("The ISO-4217 code of the currency of every amount on the document.")),
            (nameof(InvoicingDocument.ExchangeRate), DecimalNumber("How many units of BaseCurrency one unit of Currency was worth at issue, when they differ.", optional: true)),
            (nameof(InvoicingDocument.BaseCurrency), Text("The currency the store reports in, which ExchangeRate converts to.")),
            (nameof(InvoicingDocument.PricesIncludeTax), Flag("Whether the unit prices and the charge amounts include tax.")),
            (nameof(InvoicingDocument.Lines), ListOf(Record(
                "A line of an invoicing document (invoice, credit note, estimate, recurring plan). The inputs are typed or copied from a source; Net, DocumentDiscount, TaxAmount and Total are computed by the document calculator and are never typed.",
                (nameof(DocumentLine.Id), Text("The line's id, unique within the document, so a credit note can name the line it credits.")),
                (nameof(DocumentLine.Kind), Choice<DocumentLineKind>("What the line bills.")),
                (nameof(DocumentLine.ProductId), Text("The id of the product the line sells, when it sells one.")),
                (nameof(DocumentLine.Sku), Text("The product's stock keeping unit, copied when the line was added.")),
                (nameof(DocumentLine.Name), Text("The name printed on the document.")),
                (nameof(DocumentLine.Description), Text("A longer description printed under the name.")),
                (nameof(DocumentLine.Quantity), DecimalNumber("The quantity, up to six decimals. It may be negative to take an amount off.")),
                (nameof(DocumentLine.Unit), Text("The unit of the quantity, such as h or pcs.")),
                (nameof(DocumentLine.UnitPrice), DecimalNumber("The price of one unit, up to six decimals: net of tax, or including it when the document's prices include tax.")),
                (nameof(DocumentLine.DiscountPercent), DecimalNumber("The discount on the line in percent, such as 10. Ignored when DiscountAmount is set.", optional: true)),
                (nameof(DocumentLine.DiscountAmount), DecimalNumber("The discount on the line as an amount, in the document's currency.", optional: true)),
                (nameof(DocumentLine.TaxCategoryCode), Text("The tax category of the line, such as a Taxation category code, which a tax provider reads to find the line's taxes.")),
                (nameof(DocumentLine.Taxes), Taxes("The taxes of the line: typed on the document, or set by a tax provider.")),
                (nameof(DocumentLine.TaxTreatment), Choice<TaxTreatment>("How tax applies to this line, such as a zero-rated or exempt line on an otherwise taxable invoice. null takes the document's treatment, which comes from the bill-to.", optional: true)),
                (nameof(DocumentLine.TaxTreatmentReason), Text("Why no tax is charged on the line, for a treatment that is not taxable, printed on the breakdown. null takes the document's reason.")),
                (nameof(DocumentLine.ServiceStart), CalendarDate("The first day of the period the line bills, when it bills one.", optional: true)),
                (nameof(DocumentLine.ServiceEnd), CalendarDate("The last day of the period the line bills, when it bills one.", optional: true)),
                (nameof(DocumentLine.SourceType), Text("The kind of record the line was billed from, such as a time entry or a work order line.")),
                (nameof(DocumentLine.SourceId), Text("The id of the record the line was billed from.")),
                (nameof(DocumentLine.CreditedLineId), Text("On a credit note, the id of the invoice line it credits.")),
                (nameof(DocumentLine.EstimateOptions), Record(
                    "On an estimate, whether the customer may leave the line out, how a recurring line recurs, what a labor line is priced for, what a unit costs and what a section converts into. null on other documents and on estimate lines that need none of it.",
                    (nameof(EstimateLineOptions.Optional), Flag("Whether the customer may leave the line out. On a section heading, the whole section is optional.")),
                    (nameof(EstimateLineOptions.Selected), Flag("Whether an optional line, or an optional section, is in the offer. true by default.")),
                    (nameof(EstimateLineOptions.WorkRoleId), Text("On a Labor line, the id of the work role the rate cards price it for.")),
                    (nameof(EstimateLineOptions.TimeStageId), Text("On a Labor line, the id of the Time Tracker stage the rate cards price it for, or null for none.")),
                    (nameof(EstimateLineOptions.RatedUnitPrice), DecimalNumber("The price the rate cards gave one hour when the line was last priced. A unit price other than it was typed and is kept. Computed.", optional: true)),
                    (nameof(EstimateLineOptions.RateCardId), Text("The id of the rate card the price came from. Computed.")),
                    (nameof(EstimateLineOptions.UnitCost), DecimalNumber("What one unit costs the business, in the document's currency, to work out the margin. The customer never sees it.", optional: true)),
                    (nameof(EstimateLineOptions.Recurrence), Record(
                        "How often a Recurring line is billed, and for how long.",
                        (nameof(EstimateRecurrence.Frequency), Choice<EstimateRecurringFrequency>("How often it is billed.")),
                        (nameof(EstimateRecurrence.TermMonths), WholeNumber("How many months it runs, or null until it is stopped.", optional: true)),
                        (nameof(EstimateRecurrence.IsCounted), Flag("Whether its quantity is counted for each period, such as the contacts of an account; the line's own quantity is what it was when the estimate was made or sent.")))),
                    (nameof(EstimateLineOptions.ConversionTarget), Text("On a section heading, the name of the conversion target accepting turns the section into, such as Order or Project; empty for none.")))),
                (nameof(DocumentLine.Net), DecimalNumber("The line's net amount: the quantity times the unit price less the line discount, rounded to the currency, without tax. Computed.")),
                (nameof(DocumentLine.DocumentDiscount), DecimalNumber("The line's share of the document's discounts, net of tax. Computed.")),
                (nameof(DocumentLine.TaxAmount), DecimalNumber("The tax of the line, its share of the breakdown. Computed.")),
                (nameof(DocumentLine.Total), DecimalNumber("The line's total: its net, less its share of the document's discounts, plus its tax. Computed."))), "The lines, in the order they are printed.")),
            (nameof(InvoicingDocument.Charges), ListOf(Record(
                "A discount, shipping or surcharge on a whole document. Its Net and TaxAmount are computed by the document calculator.",
                (nameof(DocumentCharge.Id), Text("The charge's id, unique within the document.")),
                (nameof(DocumentCharge.Kind), Choice<DocumentChargeKind>("What the charge is.")),
                (nameof(DocumentCharge.Name), Text("The name printed on the document, such as Loyalty discount or Freight.")),
                (nameof(DocumentCharge.Percent), DecimalNumber("For a discount, the percent of the discountable lines it takes off. Ignored when Amount is set, and by shipping and surcharges.", optional: true)),
                (nameof(DocumentCharge.Amount), DecimalNumber("The amount of the charge, positive, net of tax or including it when the document's prices include tax. A discount takes it off.", optional: true)),
                (nameof(DocumentCharge.TaxCategoryCode), Text("The tax category of a shipping or surcharge, which a tax provider reads.")),
                (nameof(DocumentCharge.Taxes), Taxes("The taxes of a shipping or surcharge. A discount takes the taxes of the lines it is spread over.")),
                (nameof(DocumentCharge.TaxTreatment), Choice<TaxTreatment>("How tax applies to a shipping or surcharge. null takes the document's treatment.", optional: true)),
                (nameof(DocumentCharge.TaxTreatmentReason), Text("Why no tax is charged on a shipping or surcharge, for a treatment that is not taxable.")),
                (nameof(DocumentCharge.Net), DecimalNumber("The net amount of the charge, positive, rounded to the currency. Computed.")),
                (nameof(DocumentCharge.TaxAmount), DecimalNumber("The tax of a shipping or surcharge. Computed."))), "The discounts, shipping and surcharges on the whole document.")),
            (nameof(InvoicingDocument.Taxes), ListOf(Record(
                "One row of a document's tax breakdown: a tax and rate, the summed net it was charged on and the tax. A document that is exempt, reverse charged, zero rated or out of scope has a row with no tax and the reason, which the document prints.",
                (nameof(DocumentTax.Code), Text("The tax's code.")),
                (nameof(DocumentTax.Name), Text("The tax's name.")),
                (nameof(DocumentTax.Treatment), Choice<TaxTreatment>("How the tax applies.")),
                (nameof(DocumentTax.Rate), DecimalNumber("The rate in percent.")),
                (nameof(DocumentTax.TaxableAmount), DecimalNumber("The amount the tax was charged on.")),
                (nameof(DocumentTax.TaxAmount), DecimalNumber("The tax.")),
                (nameof(DocumentTax.IsCompound), Flag("Whether the tax was charged on the net plus the other taxes.")),
                (nameof(DocumentTax.ExemptionReason), Text("Why no tax was charged, for a row that is not taxable."))), "The tax breakdown, one row per tax and rate. Computed.")),
            (nameof(InvoicingDocument.Totals), Record(
                "The totals. Computed.",
                (nameof(DocumentTotals.Subtotal), DecimalNumber("The sum of the line nets, after the line discounts, without tax.")),
                (nameof(DocumentTotals.DiscountTotal), DecimalNumber("The discounts on the whole document, net of tax, as a positive amount.")),
                (nameof(DocumentTotals.ChargeTotal), DecimalNumber("The shipping and surcharges, net of tax.")),
                (nameof(DocumentTotals.TaxTotal), DecimalNumber("The tax, the sum of the breakdown.")),
                (nameof(DocumentTotals.RoundingAmount), DecimalNumber("The cash rounding added to reach an amount the currency can be paid in, positive or negative.")),
                (nameof(DocumentTotals.Total), DecimalNumber("The amount the document asks for.")))),
            (nameof(InvoicingDocument.IssueDate), CalendarDate("The local date the document is, or was, issued, in the site's time zone.", optional: true)),
            (nameof(InvoicingDocument.ServiceStart), CalendarDate("The first day of the period the document bills, when it bills one.", optional: true)),
            (nameof(InvoicingDocument.ServiceEnd), CalendarDate("The last day of the period the document bills, when it bills one.", optional: true)),
            (nameof(InvoicingDocument.PurchaseOrderNumber), Text("The customer's own reference, such as a purchase order number.")),
            (nameof(InvoicingDocument.Reference), Text("The store's reference.")),
            (nameof(InvoicingDocument.SourceType), Text("The kind of record the document was made from, such as an estimate, a recurring plan, a work order or an order.")),
            (nameof(InvoicingDocument.SourceId), Text("The id of the record the document was made from.")),
            (nameof(InvoicingDocument.Notes), Text("Notes printed on the document for the customer.")),
            (nameof(InvoicingDocument.Terms), Text("The terms and conditions printed on the document.")),
            (nameof(InvoicingDocument.Footer), Text("The footer printed on the document.")),
            (nameof(InvoicingDocument.InternalNote), Text("A note for staff, never shown to the customer. It may change after issue.")),
            (nameof(InvoicingDocument.CustomFields), MapOf(RecipeStepSchemaBuilders.String(), "Extra labeled values printed on the document, such as a project code.")),
            (nameof(InvoicingDocument.TemplateId), Text("The id of the business document template the document is printed with, or null for the default.")),
            (nameof(InvoicingDocument.Culture), Text("The culture the document is printed and sent in, such as fr-CA.")),
            (nameof(InvoicingDocument.IssuedUtc), UtcDateTime("The UTC time the document was issued.", optional: true)),
            (nameof(InvoicingDocument.ContentHash), Text("A hash of the issued content, which shows the document was not changed after issue.")),
            (nameof(InvoicingDocument.ArchiveFile), Text("The path of the PDF stored when the document was issued, in the tenant's private file store.")),
            (nameof(InvoicingDocument.History), ListOf(Record(
                "An entry of a document's history, which is append-only: what happened, who did it and when.",
                (nameof(DocumentEvent.Id), Text("The entry's id.")),
                (nameof(DocumentEvent.Kind), Text("What happened, one of DocumentEventKinds or a kind another module adds.")),
                (nameof(DocumentEvent.CreatedUtc), UtcDateTime("The UTC time it happened.")),
                (nameof(DocumentEvent.ActorId), Text("The id of the user who did it, or null for the system.")),
                (nameof(DocumentEvent.ActorName), Text("The name of the user who did it, as it was then.")),
                (nameof(DocumentEvent.Message), Text("A description of what happened.")),
                (nameof(DocumentEvent.Amount), DecimalNumber("An amount the entry is about, such as a payment.", optional: true)),
                (nameof(DocumentEvent.ReferenceType), Text("The kind of a record the entry names, such as a credit note or a transaction entry.")),
                (nameof(DocumentEvent.ReferenceId), Text("The id of the record the entry names."))), "The append-only history.")),
            (nameof(InvoicingDocument.CreatedUtc), UtcDateTime("When it was created, in UTC; kept.")),
        ];

    /// <summary>
    /// Gets the members only an invoice has, besides its status, settlement, payment term and amounts.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema)[] GetInvoiceMembers()
        => [
            (nameof(Invoice.Kind), Choice<InvoiceKind>("The kind of invoice.")),
            (nameof(Invoice.RevisionOfId), Text("On a revision, the id of the invoice it replaces.")),
            (nameof(Invoice.ReplacedById), Text("On an invoice that was revised, the id of the invoice that replaced it.")),
            (nameof(Invoice.RelatedInvoiceId), Text("On a debit note, the id of the invoice it relates to.")),
            (nameof(Invoice.Delivery), Choice<InvoiceDelivery>("Whether the invoice reached the customer.")),
            (nameof(Invoice.VoidedUtc), UtcDateTime("The UTC time the invoice was voided.", optional: true)),
            (nameof(Invoice.VoidReason), Text("Why the invoice was voided.")),
            (nameof(Invoice.SentUtc), UtcDateTime("The UTC time the invoice was last sent.", optional: true)),
            (nameof(Invoice.ViewedUtc), UtcDateTime("The UTC time the customer first opened the invoice.", optional: true)),
            (nameof(Invoice.PaymentTermName), Text("The payment term's name, copied at issue.")),
            (nameof(Invoice.AllowPartialPayment), Flag("Whether the payer may pay part of the amount due online.")),
            (nameof(Invoice.AutoCharge), Flag("Whether the invoice is charged to the payer's saved payment method.")),
            (nameof(Invoice.RemindersPaused), Flag("Whether reminders are paused for the invoice.")),
            (nameof(Invoice.LateFeesExempt), Flag("Whether no late fee is charged on the invoice, whatever the late-fee policies say.")),
            (nameof(Invoice.BilledItems), ListOf(Record(
                "An item of a billable source an invoice bills.",
                (nameof(InvoiceBilledItem.Source), Text("The source's type, such as charges or time.")),
                (nameof(InvoiceBilledItem.Id), Text("The item's id in the source.")),
                (nameof(InvoiceBilledItem.LineId), Text("The line that bills it."))), "The billable work and costs the invoice bills, each with the line that bills it, so they are let go when the line is taken off or the invoice is voided.")),
            (nameof(Invoice.Approval), Record(
                "Who submitted the invoice for approval, and who approved or rejected it, when it needed approval.",
                (nameof(InvoiceApproval.SubmittedBy), Text("Who submitted it for approval.")),
                (nameof(InvoiceApproval.SubmittedUtc), UtcDateTime("When it was submitted for approval, in UTC.", optional: true)),
                (nameof(InvoiceApproval.ApprovedBy), Text("Who approved it.")),
                (nameof(InvoiceApproval.ApprovedUtc), UtcDateTime("When it was approved, in UTC.", optional: true)),
                (nameof(InvoiceApproval.RejectedBy), Text("Who rejected it.")),
                (nameof(InvoiceApproval.RejectedUtc), UtcDateTime("When it was rejected, in UTC.", optional: true)),
                (nameof(InvoiceApproval.RejectionReason), Text("Why it was rejected.")))),
            (nameof(Invoice.Schedule), ListOf(Record(
                "One part of an invoice's payment schedule.",
                (nameof(InvoiceInstallment.DueDate), CalendarDate("The day the part falls due.")),
                (nameof(InvoiceInstallment.Amount), DecimalNumber("The amount, when the part is set by amount.", optional: true)),
                (nameof(InvoiceInstallment.Percent), DecimalNumber("The percent of the total, when the part is set by percent.", optional: true)),
                (nameof(InvoiceInstallment.Number), WholeNumber("The payment's number in the installment plan, once issued.")),
                (nameof(InvoiceInstallment.TransactionId), Text("The ledger transaction of the payment, once issued.")),
                (nameof(InvoiceInstallment.IssuedAmount), DecimalNumber("What the payment comes to, worked out at issue."))), "The payment schedule set by staff: when each part falls due and how much, by amount or by percent of the total. Once issued, the invoice's debt is split into these payments on the ledger by an installment plan.")),
            (nameof(Invoice.InstallmentPlanId), Text("The installment plan that collects the schedule, once the invoice is issued.")),
        ];

    /// <summary>
    /// Gets the members only a credit note has, besides the invoice it credits, its reason and its status.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema)[] GetCreditNoteMembers()
        => [
            (nameof(CreditNote.VoidedUtc), UtcDateTime("The UTC time the credit note was voided.", optional: true)),
            (nameof(CreditNote.AmountApplied), DecimalNumber("The amount taken off the invoice's balance.")),
            (nameof(CreditNote.AmountRefunded), DecimalNumber("The amount given back to the customer.")),
            (nameof(CreditNote.AmountCredited), DecimalNumber("The amount added to the customer's credit.")),
        ];

    /// <summary>
    /// Gets the members only an estimate has, besides its status and expiry date.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema)[] GetEstimateMembers()
        => [
            (nameof(Estimate.DepositPercent), DecimalNumber("The percent of the total asked as a deposit, such as 30.", optional: true)),
            (nameof(Estimate.DepositAmount), DecimalNumber("The amount asked as a deposit, used instead of DepositPercent when set.", optional: true)),
            (nameof(Estimate.OnAcceptance), Choice<EstimateConversion>("What accepting the estimate invoices at once.")),
            (nameof(Estimate.Acceptance), Record(
                "Who accepted the offer, when, from where, and the terms they were shown, as an estimate accepted before acceptances were kept as AcceptanceEvidence keeps it. New acceptances leave it empty; read both through GetAcceptanceEvidence.",
                (nameof(EstimateAcceptance.Name), Text("The name the customer typed.")),
                (nameof(EstimateAcceptance.AcceptedUtc), UtcDateTime("When they accepted, in UTC.")),
                (nameof(EstimateAcceptance.IpAddress), Text("The address they accepted from.")),
                (nameof(EstimateAcceptance.TermsShown), Text("The terms printed on the estimate they accepted.")),
                (nameof(EstimateAcceptance.UserId), Text("The user who accepted, when they were signed in.")))),
            (nameof(Estimate.AcceptanceEvidence), Record(
                "The evidence of the acceptance, kept the way every signature and assent is (Signatures): who, when, how, what the estimate said with its SHA-256, the statement they were shown, if any, the browser and the network address.",
                (nameof(AssentEvidence.Method), Choice<AssentMethod>("How the person gave their assent.")),
                (nameof(AssentEvidence.SignerName), Text("The signer's full name, as they gave it.")),
                (nameof(AssentEvidence.SignerEmail), Text("The signer's e-mail address, when it is known.")),
                (nameof(AssentEvidence.SignerUserId), Text("The id of the user who signed, when the signer was signed in as the user the document was meant for.")),
                (nameof(AssentEvidence.OtherSignedInUserId), Text("The id of a user who was signed in on the browser when the document was signed, but whom nothing links to the signer, such as a colleague whose computer was used. It is a circumstance of the signature: never treat this user as the person who signed.")),
                (nameof(AssentEvidence.RecordedByUserId), Text("The id of the staff member who recorded the assent, when it was given somewhere else (Recorded).")),
                (nameof(AssentEvidence.SignerParty), Party("The party the signer signed as or for, such as their user, contact or account.")),
                (nameof(AssentEvidence.SignedUtc), UtcDateTime("When the person signed, in UTC. Shown in the user's time zone.")),
                (nameof(AssentEvidence.DocumentTitle), Text("The title of the document signed.")),
                (nameof(AssentEvidence.DocumentVersion), Text("The version of the document signed, as its module names versions.")),
                (nameof(AssentEvidence.DocumentSha256), Text("The SHA-256 of the exact text signed, as lowercase hexadecimal.")),
                (nameof(AssentEvidence.DocumentText), Text("The text the SHA-256 was taken of, when the evidence keeps it itself because nothing else keeps the document as it was signed. The text of a signature request and of a waiver's version is kept there instead.")),
                (nameof(AssentEvidence.DocumentFormat), Text("The format and version of DocumentText, when it is not the text the person read but a fixed form of what it said, such as estimate/1.")),
                (nameof(AssentEvidence.ConsentText), Text("The consent text the person was shown, such as the agreement to sign electronically, or null when they were shown none.")),
                (nameof(AssentEvidence.ConsentTextVersion), WholeNumber("The version of the consent text the person was shown.")),
                (nameof(AssentEvidence.TypedName), Text("The name the person typed to sign, with Typed.")),
                (nameof(AssentEvidence.DrawnImage), Text("The drawn signature as a PNG data URL, with Drawn.")),
                (nameof(AssentEvidence.UserAgent), Text("The user agent of the browser the person signed with.")),
                (nameof(AssentEvidence.Address), Record(
                    "The network address the person signed from, kept the way the Signatures settings say: hashed, encrypted, as it is, or not at all.",
                    (nameof(StoredRemoteAddress.Mode), Choice<RemoteAddressStorageMode>("How the address is kept.")),
                    (nameof(StoredRemoteAddress.Value), Text("The address, as the mode keeps it.")))),
                (nameof(AssentEvidence.SignatureRequestId), Text("The id of the signature request the person signed through, when they signed through a link.")))),
            (nameof(Estimate.DeclineReason), Text("Why the customer declined, when they said.")),
            (nameof(Estimate.SentUtc), UtcDateTime("When it was sent, in UTC.", optional: true)),
            (nameof(Estimate.ClosedUtc), UtcDateTime("When the customer accepted or declined it, or it expired, in UTC.", optional: true)),
            (nameof(Estimate.Revision), WholeNumber("The revision, from 1. A revision of a sent estimate is numbered after it, such as EST-1001-2.")),
            (nameof(Estimate.BaseNumber), Text("The number the revisions of an estimate share, such as EST-1001.")),
            (nameof(Estimate.RevisionOfId), Text("The estimate this one revises.")),
            (nameof(Estimate.ReplacedById), Text("The revision that replaced this estimate.")),
            (nameof(Estimate.InvoiceIds), TextList("The invoices made from the estimate: a deposit invoice, then the invoice of the work.")),
            (nameof(Estimate.RecurringTotals), ListOf(Record(
                "The totals of an estimate's recurring lines of one frequency.",
                (nameof(EstimateRecurringTotal.Frequency), Choice<EstimateRecurringFrequency>("How often the lines are billed.")),
                (nameof(EstimateRecurringTotal.Subtotal), DecimalNumber("The lines' net amount each period.")),
                (nameof(EstimateRecurringTotal.TaxTotal), DecimalNumber("The lines' tax each period.")),
                (nameof(EstimateRecurringTotal.Total), DecimalNumber("What is billed each period."))), "The totals of the recurring lines, one per frequency. Totals holds the one-time totals. Computed.")),
            (nameof(Estimate.MonthlyRecurringTotal), DecimalNumber("What the recurring lines come to each month (a quarterly total divided by three, a yearly one by twelve), rounded to the currency. Computed.")),
            (nameof(Estimate.Conversions), ListOf(Record(
                "What a section of an accepted estimate was turned into by a conversion target, or why it could not be.",
                (nameof(EstimateConversionRecord.SectionId), Text("The section's id (Id); one record per section.")),
                (nameof(EstimateConversionRecord.Target), Text("The name of the conversion target, such as Order or Project.")),
                (nameof(EstimateConversionRecord.TargetRef), Text("The record made, as Kind:Id, once it is made.")),
                (nameof(EstimateConversionRecord.Status), Choice<EstimateConversionStatus>("Where the conversion stands.")),
                (nameof(EstimateConversionRecord.Error), Text("Why the last attempt made nothing.")),
                (nameof(EstimateConversionRecord.Attempts), WholeNumber("How many times it was tried.")),
                (nameof(EstimateConversionRecord.CreatedUtc), UtcDateTime("When the record was made, or the last attempt failed, in UTC."))), "What the sections of the accepted estimate were turned into, such as an order or a project: one record per section, made once.")),
            (nameof(Estimate.MarginApproval), Record(
                "The approval of an estimate whose margin or discount crosses a threshold, or null when none was asked.",
                (nameof(EstimateMarginApproval.Status), Choice<EstimateApprovalStatus>("Where the approval stands.")),
                (nameof(EstimateMarginApproval.OfferHash), Text("The fingerprint of the offer asked about: a changed offer needs a new approval.")),
                (nameof(EstimateMarginApproval.MarginPercent), DecimalNumber("The margin in percent when approval was asked.", optional: true)),
                (nameof(EstimateMarginApproval.DiscountPercent), DecimalNumber("The discount in percent when approval was asked.", optional: true)),
                (nameof(EstimateMarginApproval.Reasons), TextList("Why approval was needed.")),
                (nameof(EstimateMarginApproval.SubmittedBy), Text("Who asked for approval.")),
                (nameof(EstimateMarginApproval.SubmittedUtc), UtcDateTime("When approval was asked, in UTC.", optional: true)),
                (nameof(EstimateMarginApproval.DecidedBy), Text("Who approved or rejected it.")),
                (nameof(EstimateMarginApproval.DecidedUtc), UtcDateTime("When it was approved or rejected, in UTC.", optional: true)),
                (nameof(EstimateMarginApproval.Note), Text("The note of the decision.")))),
            (nameof(Estimate.OpportunityId), Text("The content item id of the sales opportunity the estimate quotes, when it quotes one.")),
            (nameof(Estimate.RecipientEmail), Text("The e-mail address the estimate is sent to, when it isn't that of BillTo, such as that of the person who signs it.")),
            (nameof(Estimate.RequiresSignature), Flag("Whether only a signature accepts the estimate. The module that collects the signature sets it, and accepts with Evidence; until then the estimate can't be marked accepted or invoiced.")),
            (nameof(Estimate.PrepaymentCredits), ListOf(Record(
                "A paid prepayment an estimate promises to deduct from the invoice made when it is accepted, such as an audit paid for before the plan it led to.",
                (nameof(EstimatePrepaymentCredit.InvoiceId), Text("The prepayment invoice.")),
                (nameof(EstimatePrepaymentCredit.InvoiceNumber), Text("The prepayment invoice's number, as the offer shows it.")),
                (nameof(EstimatePrepaymentCredit.Amount), DecimalNumber("The amount deducted, in the estimate's currency."))), "The paid prepayments the offer promises to deduct from the invoice made when it is accepted. Set when the estimate is sent.")),
        ];

    /// <summary>
    /// Gets the members only a recurring plan has, besides its name, rule, dates, mode and status.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema)[] GetRecurringPlanMembers()
        => [
            (nameof(RecurringPlan.NextRunDate), CalendarDate("The day of the next run, when the plan is active.", optional: true)),
            (nameof(RecurringPlan.RunCount), WholeNumber("How many runs made an invoice.")),
            (nameof(RecurringPlan.PaymentTermId), Text("The payment term of the invoices it makes; the bill-to's or the site's when empty.")),
            (nameof(RecurringPlan.PriceIncreasePercent), DecimalNumber("The percent the line prices rise by every PriceIncreaseEveryRuns runs, such as 3.", optional: true)),
            (nameof(RecurringPlan.BillUnbilledCharges), Flag("Whether each run also bills the customer's unbilled charges up to its day (with Invoicing Billing).")),
            (nameof(RecurringPlan.PriceIncreaseEveryRuns), WholeNumber("How many runs pass between price rises, such as 12 for a yearly rise on a monthly plan.", optional: true)),
            (nameof(RecurringPlan.UsageCharges), ListOf(Record(
                "A recurring plan's charge for a meter's usage in the period that just ended, priced by tiers.",
                (nameof(RecurringUsageCharge.MeterId), Text("The usage meter whose usage is billed.")),
                (nameof(RecurringUsageCharge.Name), Text("The name printed on the invoice lines; the period can be written in as on any plan line.")),
                (nameof(RecurringUsageCharge.TaxCategoryCode), Text("The tax category of the invoice lines it makes.")),
                (nameof(RecurringUsageCharge.TierMode), Choice<UsageTierMode>("How the tiers price the usage.")),
                (nameof(RecurringUsageCharge.Tiers), ListOf(Record(
                    "One price tier: the price of each unit up to a quantity.",
                    (nameof(UsagePriceTier.UpTo), DecimalNumber("The quantity the tier goes up to, or null for no limit.", optional: true)),
                    (nameof(UsagePriceTier.UnitPrice), DecimalNumber("The price of each unit in the tier."))), "The price tiers, lowest first; the last one has no upper bound."))), "The usage each run bills (with Invoicing Billing): a meter's usage in the period that just ended (from the previous run up to the day before this one), priced by tiers.")),
            (nameof(RecurringPlan.Runs), ListOf(Record(
                "One run of a recurring plan.",
                (nameof(RecurringPlanRun.Occurrence), CalendarDate("The occurrence the run was for, a date in the site's time zone.")),
                (nameof(RecurringPlanRun.RunUtc), UtcDateTime("When the run happened, in UTC.")),
                (nameof(RecurringPlanRun.Outcome), Choice<RecurringRunOutcome>("How it went.")),
                (nameof(RecurringPlanRun.InvoiceId), Text("The invoice it made, if any.")),
                (nameof(RecurringPlanRun.InvoiceNumber), Text("The invoice's number, once issued.")),
                (nameof(RecurringPlanRun.Message), Text("What went wrong, or a note."))), "The runs so far, newest last: what each made and how it went.")),
        ];

    private static JsonSchemaBuilder Taxes(string description)
        => ListOf(
            Record(
                "A tax that applies to a line or a charge: typed on the document, or set by a tax provider. The calculator computes the amount per tax and rate on the summed net of every line that carries it. A tax whose Treatment is not Taxable, such as a zero rate or an exemption a tax provider found, charges nothing and puts the line in a breakdown row of that treatment, with TreatmentReason.",
                (nameof(DocumentLineTax.Treatment), Choice<TaxTreatment>("How the tax applies to the line. Defaults to Taxable.")),
                (nameof(DocumentLineTax.TreatmentReason), Text("Why the tax is not charged, for a treatment that is not taxable, printed on the breakdown.")),
                (nameof(DocumentLineTax.Code), Text("The tax's code, such as VAT or a jurisdiction code. Taxes with the same code, name, rate and compound flag form one row of the breakdown.")),
                (nameof(DocumentLineTax.Name), Text("The name printed on the document, such as VAT or State sales tax.")),
                (nameof(DocumentLineTax.Rate), DecimalNumber("The rate in percent, such as 20 for 20%.")),
                (nameof(DocumentLineTax.IsCompound), Flag("Whether the tax is charged on the net plus the other taxes of the line, rather than on the net alone.")),
                (nameof(DocumentLineTax.TaxType), Text("The kind of tax the rules gave, such as VAT or a state's sales tax, for rounding per tax.")),
                (nameof(DocumentLineTax.JurisdictionId), Text("The jurisdiction that levies the tax, for rounding per jurisdiction."))),
            description);
}
