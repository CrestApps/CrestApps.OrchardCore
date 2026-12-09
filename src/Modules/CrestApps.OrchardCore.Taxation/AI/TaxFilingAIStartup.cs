using System.Globalization;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation.AI;

/// <summary>
/// Registers the sales tax return tools when Tax Returns and the Orchard Core AI Agent feature are on: list the periods,
/// read, prepare, mark ready or back to draft, mark filed, amend, record and remove payments, and delete a draft. Marking
/// filed, amending, removing a payment and deleting ask for approval.
/// </summary>
[Feature(TaxationConstants.Feature.Returns)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class TaxReturnsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxReturnsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxReturnsAIToolsStartup(IStringLocalizer<TaxReturnsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListTaxReturnPeriodsTool>(ListTaxReturnPeriodsTool.TheName)
            .WithTitle(S["List Tax Return Periods"])
            .WithDescription(S["Lists a year's sales tax filing periods of each registration, with the due date and the return's status."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddCoreAITool<GetTaxReturnTool>(GetTaxReturnTool.TheName)
            .WithTitle(S["Get Tax Return"])
            .WithDescription(S["Reads a sales tax return: taxable sales, tax collected, use tax, payments, versions and e-file submissions."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddCoreAITool<PrepareTaxReturnTool>(PrepareTaxReturnTool.TheName)
            .WithTitle(S["Prepare Tax Return"])
            .WithDescription(S["Prepares, or prepares again, a period's sales tax return or the annual reconciliation as a draft."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddCoreAITool<SetTaxReturnReadyTool>(SetTaxReturnReadyTool.TheName)
            .WithTitle(S["Set Tax Return Ready"])
            .WithDescription(S["Marks a draft sales tax return ready to file, or sends it back to draft."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddCoreAITool<MarkTaxReturnFiledTool>(MarkTaxReturnFiledTool.TheName)
            .WithTitle(S["Mark Tax Return Filed"])
            .WithDescription(S["Records that a sales tax return was filed, with the day and the confirmation number."])
            .WithCategory(S["Taxation"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<AmendTaxReturnTool>(AmendTaxReturnTool.TheName)
            .WithTitle(S["Amend Tax Return"])
            .WithDescription(S["Starts an amended return of a filed sales tax return."])
            .WithCategory(S["Taxation"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<RecordTaxReturnPaymentTool>(RecordTaxReturnPaymentTool.TheName)
            .WithTitle(S["Record Tax Return Payment"])
            .WithDescription(S["Records a payment made to the agency for a sales tax return."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddCoreAITool<RemoveTaxReturnPaymentTool>(RemoveTaxReturnPaymentTool.TheName)
            .WithTitle(S["Remove Tax Return Payment"])
            .WithDescription(S["Removes a payment recorded on a sales tax return by mistake."])
            .WithCategory(S["Taxation"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<DeleteTaxReturnTool>(DeleteTaxReturnTool.TheName)
            .WithTitle(S["Delete Tax Return"])
            .WithDescription(S["Deletes a draft sales tax return that has no payment."])
            .WithCategory(S["Taxation"])
            .AsDestructive()
            .Selectable();
    }
}

/// <summary>
/// Registers the e-filing tools when Tax E-Filing and the Orchard Core AI Agent feature are on: file a ready return through a
/// filing channel (asks for approval: it sends the return to the agency), ask the channel for the agency's answer, and
/// record the answer to a return filed by hand (asks for approval: an acceptance marks the return filed).
/// </summary>
[Feature(TaxationConstants.Feature.EFiling)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class EFilingAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EFilingAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EFilingAIToolsStartup(IStringLocalizer<EFilingAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SubmitTaxReturnEFilingTool>(SubmitTaxReturnEFilingTool.TheName)
            .WithTitle(S["Submit Tax Return E-Filing"])
            .WithDescription(S["Files a ready sales tax return electronically through a filing channel."])
            .WithCategory(S["Taxation"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<CheckEFilingStatusTool>(CheckEFilingStatusTool.TheName)
            .WithTitle(S["Check E-Filing Status"])
            .WithDescription(S["Asks the filing channel for the agency's answer to an e-file submission."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddCoreAITool<RecordEFilingAnswerTool>(RecordEFilingAnswerTool.TheName)
            .WithTitle(S["Record E-Filing Answer"])
            .WithDescription(S["Records the agency's answer to a return filed by hand: accepted or rejected."])
            .WithCategory(S["Taxation"])
            .AsDestructive()
            .Selectable();
    }
}

/// <summary>
/// Exposes the business's sales tax registrations (Taxation's <see cref="MerchantTaxRegistration"/>, not payroll's
/// employer registrations) to the generic record tools as the <c>salesTaxRegistration</c> kind when the Orchard Core AI
/// Agent feature is on. Writes replay the Tax Registrations page's editors, filing schedule included when Tax Returns is
/// on, with <c>ManageTaxation</c>. The registration number is the business's tax id: it is never shown or taken here, and
/// a person enters it on the page. A registration with returns is kept, as on the page.
/// </summary>
[Feature(TaxationConstants.Feature.Taxation)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class TaxRegistrationsAIToolsStartup : StartupBase
{
    /// <summary>
    /// The name of the record kind.
    /// </summary>
    public const string KindName = "salesTaxRegistration";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxRegistrationsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxRegistrationsAIToolsStartup(IStringLocalizer<TaxRegistrationsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIRecordKind<MerchantTaxRegistration>(KindName, kind => kind
            .WithTitle(S["Sales tax registration"])
            .WithDescription(S["a registration of the business to collect a tax (sales tax, VAT...) in a jurisdiction, whether it is active, its threshold and effective dates, and, with Tax Returns, its filing schedule: how often it files (Monthly, Quarterly, Annual), when returns are due, the return form and the annual reconciliation form. The registration number is the business's tax id: only whether it is set is shown, and a person enters it on Commerce › Taxation › Tax Registrations. A registration with returns is kept: make it inactive instead"])
            .WithPermission(TaxationPermissions.ManageTaxation)
            .UseCatalogManager<ICatalogManager<MerchantTaxRegistration>>()
            .WithProjection(registration => new
            {
                id = registration.ItemId,
                name = registration.Name,
                jurisdictionId = registration.JurisdictionId,
                taxType = registration.TaxType,
                hasRegistrationNumber = !string.IsNullOrEmpty(registration.RegistrationNumber),
                active = registration.IsActive,
                thresholdAmount = registration.ThresholdAmount,

                // Effective dates are pure dates, shown as entered.
                effectiveFrom = registration.EffectiveFromUtc?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                effectiveTo = registration.EffectiveToUtc?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                filing = registration.Filing is not { } filing ? null : new
                {
                    frequency = filing.Frequency,
                    dueMonthsAfterPeriod = filing.DueMonthsAfterPeriod,
                    dueDay = filing.DueDay,
                    moveToNextBusinessDay = filing.MoveToNextBusinessDay,
                    form = filing.Form,
                    annualForm = filing.AnnualForm,
                    annualDueMonthsAfterYear = filing.AnnualDueMonthsAfterYear,
                    annualDueDay = filing.AnnualDueDay,
                },
            })
            .WithSecretFields("RegistrationNumber")
            .WithInUseCheck(GetRegistrationUseAsync)
            .UseEditorReplay());
    }

    // As the Tax Registrations page does before it deletes one: a registration with returns is kept.
    private static async ValueTask<string> GetRegistrationUseAsync(IServiceProvider services, MerchantTaxRegistration registration, CancellationToken cancellationToken)
        => services.GetService<ITaxReturnManager>() is { } returns && await returns.HasReturnsAsync(registration.ItemId, cancellationToken)
            ? "It has tax returns, which are records of what the business filed, so it is kept: make it inactive instead (saveRecord with IsActive false)."
            : null;
}

/// <summary>
/// Adds the Tax Filing Agent while Tax Returns and the Orchard Core AI Agent feature are on. It files the business's sales
/// tax returns: periods, preparing, ready, filed, payments, amendments, e-filing (when Tax E-Filing is on) and the
/// sales tax registrations. Tools of other features are named by string, so a feature that is off just leaves its tools
/// out.
/// </summary>
[Feature(TaxationConstants.Feature.Returns)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class TaxFilingAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "tax-filing-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxFilingAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxFilingAgentStartup(IStringLocalizer<TaxFilingAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Tax Filing Agent"];
            agent.Description = S["Files the business's sales tax returns: lists each registration's filing periods and due dates, reads and prepares returns and annual reconciliations, marks them ready or back to draft, records that a return was filed, starts amended returns, records and removes payments made to the agency, deletes drafts, files returns electronically and records or checks the agency's answer, and keeps the sales tax registrations and their filing schedules. Hand it any job about sales tax or VAT returns, filing periods, due dates, tax payments to the agency, e-filing or tax registrations. Pass the registration, the period (such as 2026-10, 2026-Q3 or 2026), the return's id, amounts, days and confirmation numbers the user gave."];
            agent.Instructions = """
                You file the business's sales tax returns.
                - Start with listTaxReturnPeriods for the year: it shows each registration's periods, due dates and the return of each. Read a return with getTaxReturn before you change it; it says what can be done next.
                - prepareTaxReturn makes a draft from the period's figures (registrationId and period, or annualReconciliation for the year); with a draft's id it works the figures out again. A ready or filed return is not prepared again.
                - setTaxReturnReady marks a draft ready to file, or with ready false sends it back to draft.
                - File a ready return with submitTaxReturnEFiling when a filing channel is set up; called without format and channel it lists the ways. With the manual channel a person downloads the file from the return's page, files it on the agency's site, and you record the agency's answer with recordEFilingAnswer. checkEFilingStatus asks an automatic channel for the answer.
                - When the user filed on the agency's site without e-filing, record it with markTaxReturnFiled, the day and the confirmation number.
                - recordTaxReturnPayment records what was paid to the agency; it moves no money. removeTaxReturnPayment takes back a payment recorded by mistake.
                - A filed return is corrected only by amendTaxReturn, which starts a new draft; deleteTaxReturn removes only a draft with no payment.
                - The business's tax registrations and their filing schedules are the record kind salesTaxRegistration: listRecords, getRecord, saveRecord and deleteRecord. The registration number is never shown or set here; a person enters it on the page. A registration with returns is kept: make it inactive instead.
                - Never ask for or repeat the business's tax ids or bank details.
                """;

            agent.AddTools(
                ListTaxReturnPeriodsTool.TheName,
                GetTaxReturnTool.TheName,
                PrepareTaxReturnTool.TheName,
                SetTaxReturnReadyTool.TheName,
                MarkTaxReturnFiledTool.TheName,
                AmendTaxReturnTool.TheName,
                RecordTaxReturnPaymentTool.TheName,
                RemoveTaxReturnPaymentTool.TheName,
                DeleteTaxReturnTool.TheName,
                "submitTaxReturnEFiling",
                "checkEFilingStatus",
                "recordEFilingAnswer",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });
    }
}
