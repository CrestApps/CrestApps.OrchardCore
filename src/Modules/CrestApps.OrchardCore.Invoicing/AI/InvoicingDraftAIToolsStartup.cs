using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Invoicing.AI.Access;
using CrestApps.OrchardCore.Invoicing.AI.Calls;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Registers the AI tools that change, delete and revise invoices that are not issued yet, and that ask for and take off
/// deposits.
/// </summary>
[Feature(InvoicingConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class InvoicingDraftAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoicingDraftAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public InvoicingDraftAIToolsStartup(IStringLocalizer<InvoicingDraftAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIToolCallDescriber<InvoiceCallDescriber>(
            DeleteDraftInvoiceTool.TheName);

        services.TryAddScoped<InvoicingToolScope>();

        services.AddCoreAITool<UpdateDraftInvoiceTool>(UpdateDraftInvoiceTool.TheName)
            .WithTitle(S["Change a draft invoice"])
            .WithDescription(S["Changes who a draft invoice bills, its lines, dates, payment term, reference and notes. An issued invoice is never changed."])
            .WithCategory(S["Invoicing"])
            .AsWrite()
            .RequirePermission(InvoicingPermissions.ManageInvoices)
            .Selectable();

        services.AddCoreAITool<DeleteDraftInvoiceTool>(DeleteDraftInvoiceTool.TheName)
            .WithTitle(S["Delete a draft invoice"])
            .WithDescription(S["Deletes a draft invoice; what it billed can be billed again. An issued invoice is never deleted."])
            .WithCategory(S["Invoicing"])
            .AsDestructive()
            .RequirePermission(InvoicingPermissions.ManageInvoices)
            .Selectable();

        services.AddCoreAITool<ReviseInvoiceTool>(ReviseInvoiceTool.TheName)
            .WithTitle(S["Revise an invoice"])
            .WithDescription(S["Drafts a revision of an issued invoice nothing was paid on; issuing the revision voids the invoice it revises."])
            .WithCategory(S["Invoicing"])
            .AsWrite()
            .RequirePolicy<ReviseInvoicePolicy>()
            .Selectable();

        services.AddCoreAITool<RequestInvoiceDepositTool>(RequestInvoiceDepositTool.TheName)
            .WithTitle(S["Ask for a deposit"])
            .WithDescription(S["Drafts a deposit invoice for a percent or an amount of a draft invoice."])
            .WithCategory(S["Invoicing"])
            .AsWrite()
            .RequirePermission(InvoicingPermissions.ManageInvoices)
            .Selectable();

        services.AddCoreAITool<DeductInvoiceDepositTool>(DeductInvoiceDepositTool.TheName)
            .WithTitle(S["Take a deposit off an invoice"])
            .WithDescription(S["Takes what a customer paid on a deposit invoice off a draft invoice."])
            .WithCategory(S["Invoicing"])
            .AsWrite()
            .RequirePermission(InvoicingPermissions.ManageInvoices)
            .Selectable();
    }
}
