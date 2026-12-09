using CrestApps.Core.AI;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.TimeTracker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Registers the tools that change draft and issued invoices when Invoicing and the Orchard Core AI Agent feature are on:
/// change or delete a draft, draft a revision, reinstate a written-off invoice, delete a draft credit note, and ask for or
/// take off a deposit. Deleting asks for approval.
/// </summary>
[Feature(InvoicingConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class InvoiceChangeAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoiceChangeAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public InvoiceChangeAIToolsStartup(IStringLocalizer<InvoiceChangeAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<UpdateDraftInvoiceTool>(UpdateDraftInvoiceTool.TheName)
            .WithTitle(S["Update Draft Invoice"])
            .WithDescription(S["Changes a draft invoice: customer, lines, dates, reference and notes."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<DeleteDraftInvoiceTool>(DeleteDraftInvoiceTool.TheName)
            .WithTitle(S["Delete Draft Invoice"])
            .WithDescription(S["Deletes a draft invoice; an issued invoice is never deleted."])
            .WithCategory(S["Invoicing"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<ReviseInvoiceTool>(ReviseInvoiceTool.TheName)
            .WithTitle(S["Revise Invoice"])
            .WithDescription(S["Drafts a revision of an open invoice; issuing it voids the one it revises."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<ReinstateInvoiceTool>(ReinstateInvoiceTool.TheName)
            .WithTitle(S["Reinstate Invoice"])
            .WithDescription(S["Makes a written-off invoice owed again, with a reason."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<DeleteDraftCreditNoteTool>(DeleteDraftCreditNoteTool.TheName)
            .WithTitle(S["Delete Draft Credit Note"])
            .WithDescription(S["Deletes a draft credit note."])
            .WithCategory(S["Invoicing"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<RequestInvoiceDepositTool>(RequestInvoiceDepositTool.TheName)
            .WithTitle(S["Request Invoice Deposit"])
            .WithDescription(S["Drafts a deposit invoice for a percent or an amount of a draft invoice."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<DeductInvoiceDepositTool>(DeductInvoiceDepositTool.TheName)
            .WithTitle(S["Deduct Invoice Deposit"])
            .WithDescription(S["Takes a paid deposit off a draft invoice."])
            .WithCategory(S["Invoicing"])
            .Selectable();
    }
}

/// <summary>
/// Registers <c>getCustomerStatement</c> and <c>assessLateFee</c> when Invoicing Collections and the Orchard Core AI Agent
/// feature are on. Charging a late fee issues a debit note the customer owes, so it asks for approval.
/// </summary>
[Feature(InvoicingConstants.Features.Collections)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class InvoiceCollectionsWorkAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoiceCollectionsWorkAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public InvoiceCollectionsWorkAIToolsStartup(IStringLocalizer<InvoiceCollectionsWorkAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetCustomerStatementTool>(GetCustomerStatementTool.TheName)
            .WithTitle(S["Get Customer Statement"])
            .WithDescription(S["Reads a customer's statement: open items by how late they are, or activity over a period."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<AssessLateFeeTool>(AssessLateFeeTool.TheName)
            .WithTitle(S["Assess Late Fee"])
            .WithDescription(S["Charges the next late fee due on an overdue invoice now."])
            .WithCategory(S["Invoicing"])
            .AsDestructive()
            .Selectable();
    }
}

/// <summary>
/// Registers the billing tools when Invoicing Billing and the Orchard Core AI Agent feature are on: add unbilled charges
/// to a draft invoice, read a meter's latest usage, and record usage by hand once per event id. None asks for approval:
/// they change only drafts or record usage a plan bills later.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class BillingWorkAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BillingWorkAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BillingWorkAIToolsStartup(IStringLocalizer<BillingWorkAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<AddBillableChargesToInvoiceTool>(AddBillableChargesToInvoiceTool.TheName)
            .WithTitle(S["Add Billable Charges to Invoice"])
            .WithDescription(S["Adds chosen unbilled charges to a draft invoice."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<GetMeterUsageTool>(GetMeterUsageTool.TheName)
            .WithTitle(S["Get Meter Usage"])
            .WithDescription(S["Shows a usage meter's latest usage by customer."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<RecordMeterUsageTool>(RecordMeterUsageTool.TheName)
            .WithTitle(S["Record Meter Usage"])
            .WithDescription(S["Records usage by hand: a quantity for a customer at a time, once per event id."])
            .WithCategory(S["Invoicing"])
            .Selectable();
    }
}

/// <summary>
/// Registers <c>addTimeToInvoice</c> when Invoicing Billing, the Time Tracker and the Orchard Core AI Agent feature are on,
/// as tracked time is billed only with the Time Tracker.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(AIFeatureIds.Agent, TimeTrackerConstants.Features.TimeTracker)]
public sealed class TimeBillingAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeBillingAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TimeBillingAIToolsStartup(IStringLocalizer<TimeBillingAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddCoreAITool<AddTimeToInvoiceTool>(AddTimeToInvoiceTool.TheName)
            .WithTitle(S["Add Time to Invoice"])
            .WithDescription(S["Adds a person's tracked time over a date range, at an hourly rate, to a draft invoice."])
            .WithCategory(S["Invoicing"])
            .Selectable();
}

/// <summary>
/// Registers the signed-in customer's own invoice tools when Invoicing and the Orchard Core AI Agent feature are on: list and
/// read their invoices, and start paying chosen ones, which returns the checkout link where they pay. They act only for
/// the signed-in person, with <c>ViewOwnInvoices</c>; none asks for approval, as nothing is charged until the person pays
/// on the checkout page.
/// </summary>
[Feature(InvoicingConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyInvoicesAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyInvoicesAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyInvoicesAIToolsStartup(IStringLocalizer<MyInvoicesAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyInvoicesTool>(ListMyInvoicesTool.TheName)
            .WithTitle(S["List My Invoices"])
            .WithDescription(S["Lists the signed-in customer's own invoices with what each still owes."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<GetMyInvoiceTool>(GetMyInvoiceTool.TheName)
            .WithTitle(S["Get My Invoice"])
            .WithDescription(S["Reads one of the signed-in customer's own invoices."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<PayMyInvoicesTool>(PayMyInvoicesTool.TheName)
            .WithTitle(S["Pay My Invoices"])
            .WithDescription(S["Starts paying chosen open invoices and returns the checkout link where the customer pays."])
            .WithCategory(S["Invoicing"])
            .Selectable();
    }
}
