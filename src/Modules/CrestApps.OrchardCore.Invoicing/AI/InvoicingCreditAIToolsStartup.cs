using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Registers the credit note AI tools when Invoicing and the Orchard Core AI Agent feature are on: <c>previewCreditNote</c> prepares a draft
/// credit note and returns the token <c>issueCreditNote</c> requires; <c>issueCreditNote</c> asks for approval, because it
/// moves money or credit and an issued credit note cannot be undone.
/// </summary>
[Feature(InvoicingConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class CreditNoteAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreditNoteAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CreditNoteAIToolsStartup(IStringLocalizer<CreditNoteAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<InvoicingToolScope>();

        services.AddCoreAITool<PreviewCreditNoteTool>(PreviewCreditNoteTool.TheName)
            .WithTitle(S["Preview a credit note"])
            .WithDescription(S["Lists what is creditable on an invoice, or prepares a draft credit note and returns its total, effect and the token to issue it."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<IssueCreditNoteTool>(IssueCreditNoteTool.TheName)
            .WithTitle(S["Issue a credit note"])
            .WithDescription(S["Issues a previewed credit note: lowers what the invoice owes, refunds the payment or adds customer credit."])
            .WithCategory(S["Invoicing"])
            .AsExternal()
            .Selectable();
    }
}

/// <summary>
/// Registers the estimate AI tools and the <c>estimate</c> record kind when Invoicing Estimates and the Orchard Core AI Agent feature are on:
/// draft an estimate, change or delete a draft (deleting asks for approval), send it (asks for approval: it e-mails the
/// customer and locks the offer), record the customer's answer, revise it, cancel it (asks for approval: it can't be
/// reopened) and turn it into a draft invoice. Estimates are read with the generic record tools, and written with these
/// tools, because their editor is a controller form.
/// </summary>
[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class EstimateAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimateAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EstimateAIToolsStartup(IStringLocalizer<EstimateAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<DraftEstimateTool>(DraftEstimateTool.TheName)
            .WithTitle(S["Draft an estimate"])
            .WithDescription(S["Drafts an estimate (quote) for a customer from lines; staff check it and send it."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<SendEstimateTool>(SendEstimateTool.TheName)
            .WithTitle(S["Send an estimate"])
            .WithDescription(S["Numbers an estimate and e-mails it to the customer with the link to accept or decline it."])
            .WithCategory(S["Invoicing"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<ConvertEstimateToInvoiceTool>(ConvertEstimateToInvoiceTool.TheName)
            .WithTitle(S["Convert an estimate to an invoice"])
            .WithDescription(S["Turns a sent or accepted estimate into a draft invoice: all of it, its deposit, or a percent of its lines."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<UpdateDraftEstimateTool>(UpdateDraftEstimateTool.TheName)
            .WithTitle(S["Update Draft Estimate"])
            .WithDescription(S["Changes a draft estimate: customer, lines, dates, deposit and reference."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<DeleteDraftEstimateTool>(DeleteDraftEstimateTool.TheName)
            .WithTitle(S["Delete Draft Estimate"])
            .WithDescription(S["Deletes a draft estimate."])
            .WithCategory(S["Invoicing"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<CancelEstimateTool>(CancelEstimateTool.TheName)
            .WithTitle(S["Cancel Estimate"])
            .WithDescription(S["Withdraws a sent estimate, with a reason."])
            .WithCategory(S["Invoicing"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<RecordEstimateDecisionTool>(RecordEstimateDecisionTool.TheName)
            .WithTitle(S["Record Estimate Decision"])
            .WithDescription(S["Records that the customer accepted or declined an estimate outside the site."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddCoreAITool<ReviseEstimateTool>(ReviseEstimateTool.TheName)
            .WithTitle(S["Revise Estimate"])
            .WithDescription(S["Starts a revision of a sent estimate as a new draft."])
            .WithCategory(S["Invoicing"])
            .Selectable();

        services.AddAIRecordKind<Estimate>(InvoicingRecordKinds.EstimateKind, kind => kind
            .WithTitle(S["Estimate"])
            .WithDescription(S["a priced offer (quote) sent to a customer before the work, with its status (draft, sent, accepted, declined, expired, canceled, invoiced), lines, total, expiry and deposit; draft one with draftEstimate, change a draft with updateDraftEstimate, delete a draft with deleteDraftEstimate, send it with sendEstimate, record the customer's answer with recordEstimateDecision, revise or cancel a sent one with reviseEstimate or cancelEstimate, invoice it with convertEstimateToInvoice; the text filter matches the number, customer or reference, or a status name alone"])
            .WithPermission(InvoicingPermissions.ManageEstimates)
            .WithReadPermission(InvoicingPermissions.ViewInvoices)
            .UseCatalogManager<IEstimateManager>()
            .FindUsing(InvoicingRecordKinds.FindEstimateAsync)
            .ListUsing(InvoicingRecordKinds.ListEstimatesAsync)
            .WithProjection(InvoicingRecordKinds.DescribeEstimate)
            .ReadOnly(UpdateDraftEstimateTool.TheName, DeleteDraftEstimateTool.TheName));
    }
}

/// <summary>
/// Registers the recurring plan AI tools and the <c>recurringInvoicePlan</c> record kind when Invoicing Recurring and the
/// AI feature are on: plans are read with the generic record tools and written with these tools, because their editor is a
/// controller form. Saving, starting, running now and resuming ask for approval: each lets the recurring task issue,
/// e-mail or charge an invoice with nobody asked again; canceling and deleting ask because they can't be undone.
/// </summary>
[Feature(InvoicingConstants.Features.Recurring)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class RecurringPlanAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecurringPlanAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecurringPlanAIToolsStartup(IStringLocalizer<RecurringPlanAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<PauseOrResumeRecurringPlanTool>(PauseOrResumeRecurringPlanTool.TheName)
            .WithTitle(S["Pause or resume a recurring invoice plan"])
            .WithDescription(S["Pauses a recurring invoice plan, skipping its runs meanwhile, or resumes it from its next date."])
            .WithCategory(S["Invoicing"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<SaveRecurringInvoicePlanTool>(SaveRecurringInvoicePlanTool.TheName)
            .WithTitle(S["Save Recurring Invoice Plan"])
            .WithDescription(S["Creates or changes a recurring invoice plan: customer, lines, schedule and what each run does."])
            .WithCategory(S["Invoicing"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<ActivateRecurringPlanTool>(ActivateRecurringPlanTool.TheName)
            .WithTitle(S["Activate Recurring Plan"])
            .WithDescription(S["Starts a draft recurring invoice plan."])
            .WithCategory(S["Invoicing"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<RunRecurringPlanNowTool>(RunRecurringPlanNowTool.TheName)
            .WithTitle(S["Run Recurring Plan Now"])
            .WithDescription(S["Makes the invoices of a plan's runs due today, now."])
            .WithCategory(S["Invoicing"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<CancelRecurringPlanTool>(CancelRecurringPlanTool.TheName)
            .WithTitle(S["Cancel Recurring Plan"])
            .WithDescription(S["Ends a recurring invoice plan for good."])
            .WithCategory(S["Invoicing"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<DeleteRecurringPlanTool>(DeleteRecurringPlanTool.TheName)
            .WithTitle(S["Delete Recurring Plan"])
            .WithDescription(S["Deletes a draft recurring invoice plan."])
            .WithCategory(S["Invoicing"])
            .AsDestructive()
            .Selectable();

        services.AddAIRecordKind<RecurringPlan>(InvoicingRecordKinds.RecurringPlanKind, kind => kind
            .WithTitle(S["Recurring invoice plan"])
            .WithDescription(S["a plan that makes an invoice for a customer on a schedule (as a draft, issued, issued and e-mailed, or issued and charged to the saved payment method), with its status (draft, active, paused, completed, canceled), next run and recent runs; add or change it with saveRecurringInvoicePlan, start it with activateRecurringPlan, pause or resume it with pauseOrResumeRecurringPlan, run today's runs with runRecurringPlanNow, end it with cancelRecurringPlan, delete a draft with deleteRecurringPlan; the text filter matches the name, customer or reference, or a status name alone"])
            .WithPermission(InvoicingPermissions.ManageRecurringInvoices)
            .WithReadPermission(InvoicingPermissions.ViewInvoices)
            .UseCatalogManager<IRecurringPlanManager>()
            .FindUsing(InvoicingRecordKinds.FindRecurringPlanAsync)
            .ListUsing(InvoicingRecordKinds.ListRecurringPlansAsync)
            .WithProjection(InvoicingRecordKinds.DescribeRecurringPlan)
            .ReadOnly(SaveRecurringInvoicePlanTool.TheName, DeleteRecurringPlanTool.TheName));
    }
}

/// <summary>
/// Registers the <c>usageMeter</c> and <c>billableItem</c> record kinds when Invoicing Billing and the Orchard Core AI Agent feature are on.
/// Both are written through their admin editors (display drivers), with the permission of their admin pages; a charge an
/// invoice bills is neither changed nor deleted, as on the Unbilled charges page.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class BillingAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BillingAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BillingAIToolsStartup(IStringLocalizer<BillingAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIRecordKind<UsageMeter>(InvoicingRecordKinds.UsageMeterKind, kind => kind
            .WithTitle(S["Usage meter"])
            .WithDescription(S["a usage meter that counts what customers use (API calls, gigabytes...) under a unique lowercase code, summed, as a maximum or as the last value, which recurring invoice plans bill by tiers; a deleted meter keeps its usage records, and the plans that bill it stop billing it"])
            .WithPermission(InvoicingPermissions.ManageInvoices)
            .UseCatalogManager<IUsageMeterManager>()
            .ListUsing(InvoicingRecordKinds.ListUsageMetersAsync)
            .WithProjection(InvoicingRecordKinds.DescribeUsageMeter)
            .UseEditorReplay());

        services.AddAIRecordKind<BillableItem>(InvoicingRecordKinds.BillableItemKind, kind => kind
            .WithTitle(S["Billable charge"])
            .WithDescription(S["a charge kept to bill a customer later (an expense with a markup, a fee...), offered on the customer's next draft invoice; a charge an invoice bills is not changed or deleted; the text filter matches the description or customer, or unbilled or billed alone"])
            .WithPermission(InvoicingPermissions.ManageInvoices)
            .UseCatalogManager<IBillableItemManager>()
            .ListUsing(InvoicingRecordKinds.ListBillableItemsAsync)
            .WithProjection(InvoicingRecordKinds.DescribeBillableItem)
            .WithInUseCheck(InvoicingRecordKinds.GetBillableItemUseAsync)
            .UseEditorReplay());
    }
}
