using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI;
using CrestApps.OrchardCore.Payroll.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Adds the Payroll AI tools: a person's own pay statement explained, and what changed in a pay run since the last one.
/// They need the Orchard Core AI Agent feature.
/// </summary>
[Feature(PayrollConstants.Features.AI)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        PayrollRecordKinds.Register(services, S);

        services.AddCoreAITool<ListPayRunsTool>(ListPayRunsTool.ToolName)
            .WithTitle(S["List Pay Runs"])
            .WithDescription(S["Lists pay runs you may view, newest first. Filter by employer id or status. Use the returned id for run actions."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<GetPayRunTool>(GetPayRunTool.ToolName)
            .WithTitle(S["Get Pay Run"])
            .WithDescription(S["Reads one pay run by id, including approval, warnings, inputs, statement ids and questions raised by staff."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<GetPayStatementTool>(GetPayStatementTool.ToolName)
            .WithTitle(S["Get Pay Statement"])
            .WithDescription(S["Reads a statement id from getPayRun. Payment positions start at one. Account and tax identifiers are omitted."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<CalculatePayRunTool>(CalculatePayRunTool.ToolName)
            .WithTitle(S["Calculate Pay Run"])
            .WithDescription(S["Recalculates gross to net. Omit staffMemberIds for everyone, or give a nonempty list of staff ids."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<SubmitPayRunTool>(SubmitPayRunTool.ToolName)
            .WithTitle(S["Submit Pay Run"])
            .WithDescription(S["Submits a calculated run for approval. The approver decides separately."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<ProcessPayRunTool>(ProcessPayRunTool.ToolName)
            .WithTitle(S["Process Pay Run"])
            .WithDescription(S["Finalizes an approved run and pays staff. This can move real money. Confirm the employer, run and totals first."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<CancelPayRunTool>(CancelPayRunTool.ToolName)
            .WithTitle(S["Cancel Pay Run"])
            .WithDescription(S["Cancels an unprocessed run with a reason."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<VoidPayStatementTool>(VoidPayStatementTool.ToolName)
            .WithTitle(S["Void Pay Statement"])
            .WithDescription(S["Voids a pay statement with a reason. Check the statement and payment status first."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<ReissuePayStatementPaymentTool>(ReissuePayStatementPaymentTool.ToolName)
            .WithTitle(S["Reissue Pay Statement Payment"])
            .WithDescription(S["Pays a final statement payment again. Choose its one-based position and either a check or the original method. This can move real money."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<CreatePayRunTool>(CreatePayRunTool.ToolName)
            .WithTitle(S["Create Pay Run"])
            .WithDescription(S["Opens a regular or off-cycle run."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<AddPayRunInputTool>(AddPayRunInputTool.ToolName)
            .WithTitle(S["Add Pay Run Input"])
            .WithDescription(S["Adds hours, a rate or an amount for one person."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<DeletePayRunInputTool>(DeletePayRunInputTool.ToolName)
            .WithTitle(S["Delete Pay Run Input"])
            .WithDescription(S["Removes one input from an open run."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<ListPayProfilesTool>(ListPayProfilesTool.ToolName)
            .WithTitle(S["List Pay Profiles"])
            .WithDescription(S["Lists pay profiles and blockers."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<GetPayProfileTool>(GetPayProfileTool.ToolName)
            .WithTitle(S["Get Pay Profile"])
            .WithDescription(S["Shows a pay profile, its payment split and deductions."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<PreviewPayTool>(PreviewPayTool.ToolName)
            .WithTitle(S["Preview Pay"])
            .WithDescription(S["Calculates pay for a period without saving it."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<DeletePayProfileTool>(DeletePayProfileTool.ToolName)
            .WithTitle(S["Delete pay profile"])
            .WithDescription(S["Deletes an unused pay profile. Profiles with statements must be retained."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<SavePayProfileTool>(SavePayProfileTool.ToolName)
            .WithTitle(S["Save pay profile"])
            .WithDescription(S["Creates a profile for a staff member and employer or edits by profileId. Omitted settings stay unchanged. Supply a complete home address or append one dated election. Enter tax identifiers and deposit instructions only on the payroll page."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<SetEmployerTaxRateTool>(SetEmployerTaxRateTool.ToolName)
            .WithTitle(S["Set Employer Tax Rate"])
            .WithDescription(S["Sets a dated assigned rate or multiplier for an employer and tax code. Other dates stay unchanged."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddAIAgent("payroll-setup-agent", agent =>
        {
            agent.DisplayText = S["Payroll Setup Agent"];
            agent.Description = S["Manages pay profiles and garnishment orders within the caller's employer permissions."];
            agent.Instructions = """
                Use payrollEmployer records to look up employers and assigned rates. Change one dated rate with setEmployerTaxRate.
                Save payroll records with saveRecordWithApproval. Use payItem records for recurring earnings and deductions, garnishmentOrder for withholding, and payCode and paySchedule for setup.
                Read the profile before changing it. Confirm the employer and staff member when ambiguous.
                Never ask for passwords, tax identifiers or account numbers. Direct the caller to the payroll page for private details.
                Retrying a garnishment sends money. Identify the statement and order before requesting approval.
                """;
            agent.AddTools(ListPayProfilesTool.ToolName, GetPayProfileTool.ToolName, PreviewPayTool.ToolName,
                ReleaseGarnishmentTool.ToolName, RetryGarnishmentPaymentTool.ToolName, DeletePayProfileTool.ToolName, SavePayProfileTool.ToolName, SetEmployerTaxRateTool.ToolName,
                "listRecords", "getRecord", "saveRecord", "saveRecordWithApproval", "deleteRecord");
        });

        services.AddAIAgent("payroll-agent", agent =>
        {
            agent.DisplayText = S["Payroll Agent"];
            agent.Description = S["Reads pay runs and statements, compares runs, calculates and submits payroll, processes approved runs and handles cancellations, voids and replacement payments."];
            agent.Instructions = """
                Find the employer and run with listPayRuns. Use getPayRun to check totals, blockers, approval and staff questions.
                Use statement ids from that run. Before processing or replacing a payment, state who will be paid and how much.
                Never request account numbers, tax ids or passwords. Give the confirmation link when asked to confirm a password.
                Report a payment as successful only when the service confirms it. Check the current state before retrying.
                """;
            agent.AddTools(
                CreatePayRunTool.ToolName,
                AddPayRunInputTool.ToolName,
                DeletePayRunInputTool.ToolName,
                ListPayProfilesTool.ToolName,
                GetPayProfileTool.ToolName,
                PreviewPayTool.ToolName,
                ListPayRunsTool.ToolName,
                GetPayRunTool.ToolName,
                GetPayStatementTool.ToolName,
                CalculatePayRunTool.ToolName,
                SubmitPayRunTool.ToolName,
                ProcessPayRunTool.ToolName,
                CancelPayRunTool.ToolName,
                VoidPayStatementTool.ToolName,
                ReissuePayStatementPaymentTool.ToolName,
                PayRunChangesTool.ToolName);
        });

        services.AddCoreAITool<MyPayStatementTool>(MyPayStatementTool.ToolName)
            .WithTitle(S["Explain my pay statement"])
            .WithDescription(S["Explains the user's own pay statement and what changed since the pay before it."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<PayRunChangesTool>(PayRunChangesTool.ToolName)
            .WithTitle(S["What changed since the last pay run"])
            .WithDescription(S["Compares a pay run with the run before it, for the employers the user may see."])
            .WithCategory(S["Payroll"])
            .Selectable();
    }
}

/// <summary>Registers the tools that also require the Garnishments feature.</summary>
[Feature(PayrollConstants.Features.AI)]
[RequireFeatures(AIFeatureIds.Agent, PayrollConstants.Features.Garnishments)]
public sealed class GarnishmentToolsStartup(IStringLocalizer<GarnishmentToolsStartup> S) : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ReleaseGarnishmentTool>(ReleaseGarnishmentTool.ToolName)
            .WithTitle(S["Release garnishment"])
            .WithDescription(S["Releases a garnishment order to stop further withholding."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<RetryGarnishmentPaymentTool>(RetryGarnishmentPaymentTool.ToolName)
            .WithTitle(S["Retry garnishment payment"])
            .WithDescription(S["Retries the actual payment to the payee for a statement and order."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequireApproval()
            .Selectable();
    }
}

/// <summary>Registers the tools that also require the SelfService feature.</summary>
[Feature(PayrollConstants.Features.AI)]
[RequireFeatures(AIFeatureIds.Agent, PayrollConstants.Features.SelfService)]
public sealed class MyPayToolsStartup(IStringLocalizer<MyPayToolsStartup> S) : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyPayStatementsTool>(ListMyPayStatementsTool.ToolName)
            .WithTitle(S["List My Pay Statements"])
            .WithDescription(S["Lists your issued statements and coming pay open for review."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<ReviewMyPayStatementTool>(ReviewMyPayStatementTool.ToolName)
            .WithTitle(S["Review My Pay Statement"])
            .WithDescription(S["Confirms your coming pay or sends payroll your question."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<ListMyTaxFormsTool>(ListMyTaxFormsTool.ToolName)
            .WithTitle(S["List My Tax Forms"])
            .WithDescription(S["Lists your filed payroll tax forms by year."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<UpdateMyTaxElectionTool>(UpdateMyTaxElectionTool.ToolName)
            .WithTitle(S["Update my tax election"])
            .WithDescription(S["Adds a dated election to your own pay profile."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddAIAgent("my-pay-agent", agent =>
        {
            agent.DisplayText = S["My Pay Agent"];
            agent.Description = S["Helps the signed-in person with their own pay statements, payroll questions, tax forms and bank accounts."];
            agent.Instructions = """
                Use listMyPayStatements to find a statement and payrollMyPayStatement to explain it.
                Review coming pay only when the person explicitly confirms it or supplies a question for payroll.
                Use listMyTaxForms for filed forms. Direct the person to My Pay for the documents.
                If password confirmation is needed, give the person the link. Never ask for passwords, tax ids or account numbers.
                Close an account only when the person identifies it and asks to close it.
                """;
            agent.AddTools(MyPayStatementTool.ToolName, ListMyPayStatementsTool.ToolName, ReviewMyPayStatementTool.ToolName,
                ListMyTaxFormsTool.ToolName, UpdateMyTaxElectionTool.ToolName, "listMyBankAccounts", "closeMyBankAccount");
        });
    }
}
