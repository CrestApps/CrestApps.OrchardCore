using CrestApps.Core.AI;
using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation.AI;

/// <summary>
/// Registers <c>saveTaxRule</c> and <c>deleteTaxRule</c> when Taxation and the Orchard Core AI Agent feature are on. The
/// <c>taxRule</c> kind (<see cref="TaxRulesAIToolsStartup"/>) names them. Deleting a rule asks for approval.
/// </summary>
[Feature(TaxationConstants.Feature.Taxation)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class TaxRuleToolsAIStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxRuleToolsAIStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxRuleToolsAIStartup(IStringLocalizer<TaxRuleToolsAIStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveTaxRuleTool>(SaveTaxRuleTool.TheName)
            .WithTitle(S["Save Tax Rule"])
            .WithDescription(S["Adds a sales tax rule for a calculation method, or changes one."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddCoreAITool<DeleteTaxRuleTool>(DeleteTaxRuleTool.TheName)
            .WithTitle(S["Delete Tax Rule"])
            .WithDescription(S["Deletes a sales tax rule."])
            .WithCategory(S["Taxation"])
            .AsDestructive()
            .Selectable();
    }
}

/// <summary>
/// Registers <c>saveTaxTable</c> and <c>deleteTaxTable</c> when Tax Tables and the Orchard Core AI Agent feature are on.
/// Deleting a table asks for approval.
/// </summary>
[Feature(TaxationConstants.Feature.Tables)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class TaxTablesAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxTablesAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxTablesAIToolsStartup(IStringLocalizer<TaxTablesAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveTaxTableTool>(SaveTaxTableTool.TheName)
            .WithTitle(S["Save Tax Table"])
            .WithDescription(S["Adds or changes a tax table: its effective dates and rows."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddCoreAITool<DeleteTaxTableTool>(DeleteTaxTableTool.TheName)
            .WithTitle(S["Delete Tax Table"])
            .WithDescription(S["Deletes a tax table that no rule uses."])
            .WithCategory(S["Taxation"])
            .AsDestructive()
            .Selectable();
    }
}

/// <summary>
/// Registers the income tax rule tools and the read-only <c>incomeTaxRule</c> record kind when Income Tax and the Orchard
/// Core AI Agent feature are on: <c>saveIncomeTaxRule</c> (a rule's kind is fixed when it is created, so the record tools
/// cannot write it), <c>deleteIncomeTaxRule</c> (asks for approval) and <c>verifyIncomeTaxRule</c>.
/// </summary>
[Feature(TaxationConstants.Feature.IncomeTax)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class IncomeTaxAIToolsStartup : StartupBase
{
    /// <summary>
    /// The name of the record kind.
    /// </summary>
    public const string KindName = "incomeTaxRule";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IncomeTaxAIToolsStartup(IStringLocalizer<IncomeTaxAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveIncomeTaxRuleTool>(SaveIncomeTaxRuleTool.TheName)
            .WithTitle(S["Save Income Tax Rule"])
            .WithDescription(S["Adds or changes an income tax withholding or contribution rule."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddCoreAITool<DeleteIncomeTaxRuleTool>(DeleteIncomeTaxRuleTool.TheName)
            .WithTitle(S["Delete Income Tax Rule"])
            .WithDescription(S["Deletes an income tax rule."])
            .WithCategory(S["Taxation"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<VerifyIncomeTaxRuleTool>(VerifyIncomeTaxRuleTool.TheName)
            .WithTitle(S["Verify Income Tax Rule"])
            .WithDescription(S["Marks an income tax rule as checked against a source, or clears the mark."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddAIRecordKind<IncomeTaxRule>(KindName, kind => kind
            .WithTitle(S["Income tax rule"])
            .WithDescription(S["an income tax withholding or contribution rule that payroll works taxes on income out with: the tax code, jurisdiction, payer, residency, income kinds and dates, its kind (source: flat rate, share of another tax, tax table, fixed amount or a country's withholding method) and that kind's values, such as the rate, each payer's own value (payerValue), the table, the wage base, or the method's tables and parameters, and whether it was checked against the agency's publications. Change it with saveIncomeTaxRule, delete it with deleteIncomeTaxRule, mark it checked with verifyIncomeTaxRule"])
            .WithPermission(TaxationPermissions.ManageIncomeTaxRules)
            .UseCatalogManager<IIncomeTaxRuleManager>()
            .WithProjection(IncomeTaxRuleProjection.Describe)
            .ReadOnly(SaveIncomeTaxRuleTool.TheName, DeleteIncomeTaxRuleTool.TheName));
    }
}

/// <summary>
/// Registers <c>checkTaxFormFormula</c> and the read-only <c>taxForm</c> record kind when Tax Forms and the Orchard Core AI
/// Agent feature are on. Forms are read here and changed on their page, because their formulas are complex.
/// </summary>
[Feature(TaxationConstants.Feature.TaxForms)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class TaxFormsAIToolsStartup : StartupBase
{
    /// <summary>
    /// The name of the record kind.
    /// </summary>
    public const string KindName = "taxForm";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxFormsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxFormsAIToolsStartup(IStringLocalizer<TaxFormsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<CheckTaxFormFormulaTool>(CheckTaxFormFormulaTool.TheName)
            .WithTitle(S["Check Tax Form Formula"])
            .WithDescription(S["Checks a tax form field's formula and says what is wrong with it."])
            .WithCategory(S["Taxation"])
            .Selectable();

        services.AddAIRecordKind<TaxForm>(KindName, kind => kind
            .WithTitle(S["Tax form"])
            .WithDescription(S["a tax form (a sales tax return, a wage statement...) with its source, jurisdiction, period, values by year, checks and fields with their formulas. Read-only here: forms are changed on Commerce › Taxation › Tax Forms, because their formulas are complex; check a field's formula with checkTaxFormFormula"])
            .WithPermission(TaxationPermissions.ManageTaxForms)
            .UseCatalogManager<ITaxFormManager>()
            .WithProjection(TaxFormProjection.Describe)
            .ReadOnly());
    }
}

/// <summary>
/// Registers <c>setProductTaxCategory</c> when Taxation and the Orchard Core AI Agent feature are on: whether a product is
/// taxed and its tax codes, as the Taxation part of the product's editor sets them. It publishes the change unless asked to save a draft.
/// </summary>
[Feature(TaxationConstants.Feature.Taxation)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProductTaxationAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductTaxationAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProductTaxationAIToolsStartup(IStringLocalizer<ProductTaxationAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddCoreAITool<SetProductTaxCategoryTool>(SetProductTaxCategoryTool.TheName)
            .WithTitle(S["Set Product Tax Category"])
            .WithDescription(S["Sets whether a product is taxable and its tax category and classification codes."])
            .WithCategory(S["Taxation"])
            .Selectable();
}

/// <summary>
/// Adds the Finance Setup Agent while Taxation and the Orchard Core AI Agent feature are on. It keeps the setup the money
/// documents and payroll work from: sales tax categories, types, jurisdictions, rules and tables, income tax rules, tax
/// forms, exchange rates and the business document templates. Tools of other features (income tax, tax forms, exchange
/// rates, the record tools) are named by string, so a feature that is off just leaves its tools out.
/// </summary>
[Feature(TaxationConstants.Feature.Taxation)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class FinanceSetupAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "finance-setup-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FinanceSetupAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FinanceSetupAgentStartup(IStringLocalizer<FinanceSetupAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Finance Setup Agent"];
            agent.Description = S["Keeps the finance setup: sales tax categories, tax types, jurisdictions, tax rules and tax tables; income tax withholding and contribution rules and their verification; tax forms and their formulas; a product's tax category; exchange rates; and the business document templates invoices, estimates, statements and receipts print with. Hand it any job about setting up or changing how sales tax or income tax is worked out, tax tables, tax forms, exchange rates or document templates. Pass the names, codes, rates, amounts, dates and ids the user gave."];
            agent.Instructions = """
                You keep the finance setup the money documents and payroll work from.
                - The record kinds you list, read and change with listRecords, getRecord, saveRecord and deleteRecord: taxCategory, taxType and taxJurisdiction (sales tax setup), exchangeRate (rates entered by hand), and businessDocumentTemplate (how invoices, estimates, statements and receipts look). listRecords with no kind lists every kind.
                - taxRule and taxTable are read with listRecords and getRecord, and changed with saveTaxRule, deleteTaxRule, saveTaxTable and deleteTaxTable. A rule is added for one calculation method, which can't change afterwards, and its name is set when it is added; a table's rows given replace all of its rows. A table a rule uses is not deleted.
                - incomeTaxRule is read with listRecords and getRecord, and changed with saveIncomeTaxRule and deleteIncomeTaxRule. A rule is added for one kind (source), which can't change afterwards, and takes only the values its kind owns. Any change clears its verification: mark it checked again with verifyIncomeTaxRule and the source the user checked it against.
                - taxForm is read-only here: read a form with getRecord, check a field's formula with checkTaxFormFormula, and send the user to the form's page to change it.
                - setProductTaxCategory sets whether a product is taxed and its tax category, classification and external codes, as the product editor's Taxation part does; it publishes the change unless asked to save a draft.
                - getExchangeRate gives the rate invoices use for a currency on a day.
                - Read a record before you change it, and change only what the user asked for.
                """;

            agent.AddTools(
                SaveTaxRuleTool.TheName,
                DeleteTaxRuleTool.TheName,
                "saveTaxTable",
                "deleteTaxTable",
                "saveIncomeTaxRule",
                "deleteIncomeTaxRule",
                "verifyIncomeTaxRule",
                "checkTaxFormFormula",
                SetProductTaxCategoryTool.TheName,
                "getExchangeRate",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");

            agent.AddSupportingTools("listProducts");
        });
    }
}
