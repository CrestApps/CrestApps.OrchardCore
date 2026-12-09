using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.ExchangeRates.AI;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Taxation.AI;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Transactions.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// Every finance tool added for issue #1412 refuses a caller who is not signed in and a signed-in caller without the
/// permission of its page, before it reads a record or changes anything.
/// </summary>
public sealed class FinanceToolRefusalTests
{
    public static TheoryData<string> Tools => new(
    [
        ListTaxReturnPeriodsTool.TheName,
        GetTaxReturnTool.TheName,
        PrepareTaxReturnTool.TheName,
        SetTaxReturnReadyTool.TheName,
        MarkTaxReturnFiledTool.TheName,
        AmendTaxReturnTool.TheName,
        RecordTaxReturnPaymentTool.TheName,
        RemoveTaxReturnPaymentTool.TheName,
        DeleteTaxReturnTool.TheName,
        SubmitTaxReturnEFilingTool.TheName,
        CheckEFilingStatusTool.TheName,
        RecordEFilingAnswerTool.TheName,
        SaveTaxRuleTool.TheName,
        DeleteTaxRuleTool.TheName,
        SaveTaxTableTool.TheName,
        DeleteTaxTableTool.TheName,
        SaveIncomeTaxRuleTool.TheName,
        DeleteIncomeTaxRuleTool.TheName,
        VerifyIncomeTaxRuleTool.TheName,
        CheckTaxFormFormulaTool.TheName,
        GetExchangeRateTool.TheName,
        UpdateDraftEstimateTool.TheName,
        DeleteDraftEstimateTool.TheName,
        CancelEstimateTool.TheName,
        RecordEstimateDecisionTool.TheName,
        ReviseEstimateTool.TheName,
        SaveRecurringInvoicePlanTool.TheName,
        ActivateRecurringPlanTool.TheName,
        RunRecurringPlanNowTool.TheName,
        CancelRecurringPlanTool.TheName,
        DeleteRecurringPlanTool.TheName,
        AddBillableChargesToInvoiceTool.TheName,
        AddTimeToInvoiceTool.TheName,
        GetMeterUsageTool.TheName,
        RecordMeterUsageTool.TheName,
        RequestInvoiceDepositTool.TheName,
        DeductInvoiceDepositTool.TheName,
        AssessLateFeeTool.TheName,
        UpdateDraftInvoiceTool.TheName,
        DeleteDraftInvoiceTool.TheName,
        ReviseInvoiceTool.TheName,
        ReinstateInvoiceTool.TheName,
        DeleteDraftCreditNoteTool.TheName,
        GetCustomerStatementTool.TheName,
        SendInvoiceReminderTool.ToolName,
        ListMyInvoicesTool.TheName,
        GetMyInvoiceTool.TheName,
        PayMyInvoicesTool.TheName,
        GetMyStatementTool.TheName,
        PayMyTransactionTool.TheName,
        GetMyPaymentReceiptTool.TheName,
        GetPaymentReceiptTool.TheName,
        SetTransactionRemindersPausedTool.TheName,
    ]);

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_RefusesNobody_AndACallerWithoutThePermission(string toolName)
    {
        // Arrange
        var arguments = toolName == RecordEstimateDecisionTool.TheName ? new Dictionary<string, object> { ["decision"] = "declined" } : [];

        await using var anonymous = Build(signedIn: false);
        await using var denied = Build(signedIn: true);

        // Act
        var nobody = await AgentToolTestContext.InvokeAsync(Create(toolName), anonymous, arguments);
        var refused = await AgentToolTestContext.InvokeAsync(Create(toolName), denied, arguments);

        // Assert
        Assert.Contains("not allowed", nobody, StringComparison.Ordinal);
        Assert.Contains("not allowed", refused, StringComparison.Ordinal);
    }

    private static ServiceProvider Build(bool signedIn)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize: (_, _) => false);
        var caller = signedIn
            ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, AgentToolTestContext.UserId), new Claim(ClaimTypes.Name, AgentToolTestContext.UserName)], "Test"))
            : new ClaimsPrincipal(new ClaimsIdentity());

        services.AddSingleton<IUserAccessor>(new CallerAccessor(caller));

        return services.BuildServiceProvider();
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            ListTaxReturnPeriodsTool.TheName => new ListTaxReturnPeriodsTool(),
            GetTaxReturnTool.TheName => new GetTaxReturnTool(),
            PrepareTaxReturnTool.TheName => new PrepareTaxReturnTool(),
            SetTaxReturnReadyTool.TheName => new SetTaxReturnReadyTool(),
            MarkTaxReturnFiledTool.TheName => new MarkTaxReturnFiledTool(),
            AmendTaxReturnTool.TheName => new AmendTaxReturnTool(),
            RecordTaxReturnPaymentTool.TheName => new RecordTaxReturnPaymentTool(),
            RemoveTaxReturnPaymentTool.TheName => new RemoveTaxReturnPaymentTool(),
            DeleteTaxReturnTool.TheName => new DeleteTaxReturnTool(),
            SubmitTaxReturnEFilingTool.TheName => new SubmitTaxReturnEFilingTool(),
            CheckEFilingStatusTool.TheName => new CheckEFilingStatusTool(),
            RecordEFilingAnswerTool.TheName => new RecordEFilingAnswerTool(),
            SaveTaxRuleTool.TheName => new SaveTaxRuleTool(),
            DeleteTaxRuleTool.TheName => new DeleteTaxRuleTool(),
            SaveTaxTableTool.TheName => new SaveTaxTableTool(),
            DeleteTaxTableTool.TheName => new DeleteTaxTableTool(),
            SaveIncomeTaxRuleTool.TheName => new SaveIncomeTaxRuleTool(),
            DeleteIncomeTaxRuleTool.TheName => new DeleteIncomeTaxRuleTool(),
            VerifyIncomeTaxRuleTool.TheName => new VerifyIncomeTaxRuleTool(),
            CheckTaxFormFormulaTool.TheName => new CheckTaxFormFormulaTool(),
            GetExchangeRateTool.TheName => new GetExchangeRateTool(),
            UpdateDraftEstimateTool.TheName => new UpdateDraftEstimateTool(),
            DeleteDraftEstimateTool.TheName => new DeleteDraftEstimateTool(),
            CancelEstimateTool.TheName => new CancelEstimateTool(),
            RecordEstimateDecisionTool.TheName => new RecordEstimateDecisionTool(),
            ReviseEstimateTool.TheName => new ReviseEstimateTool(),
            SaveRecurringInvoicePlanTool.TheName => new SaveRecurringInvoicePlanTool(),
            ActivateRecurringPlanTool.TheName => new ActivateRecurringPlanTool(),
            RunRecurringPlanNowTool.TheName => new RunRecurringPlanNowTool(),
            CancelRecurringPlanTool.TheName => new CancelRecurringPlanTool(),
            DeleteRecurringPlanTool.TheName => new DeleteRecurringPlanTool(),
            AddBillableChargesToInvoiceTool.TheName => new AddBillableChargesToInvoiceTool(),
            AddTimeToInvoiceTool.TheName => new AddTimeToInvoiceTool(),
            GetMeterUsageTool.TheName => new GetMeterUsageTool(),
            RecordMeterUsageTool.TheName => new RecordMeterUsageTool(),
            RequestInvoiceDepositTool.TheName => new RequestInvoiceDepositTool(),
            DeductInvoiceDepositTool.TheName => new DeductInvoiceDepositTool(),
            AssessLateFeeTool.TheName => new AssessLateFeeTool(),
            UpdateDraftInvoiceTool.TheName => new UpdateDraftInvoiceTool(),
            DeleteDraftInvoiceTool.TheName => new DeleteDraftInvoiceTool(),
            ReviseInvoiceTool.TheName => new ReviseInvoiceTool(),
            ReinstateInvoiceTool.TheName => new ReinstateInvoiceTool(),
            DeleteDraftCreditNoteTool.TheName => new DeleteDraftCreditNoteTool(),
            GetCustomerStatementTool.TheName => new GetCustomerStatementTool(),
            SendInvoiceReminderTool.ToolName => new SendInvoiceReminderTool(),
            ListMyInvoicesTool.TheName => new ListMyInvoicesTool(),
            GetMyInvoiceTool.TheName => new GetMyInvoiceTool(),
            PayMyInvoicesTool.TheName => new PayMyInvoicesTool(),
            GetMyStatementTool.TheName => new GetMyStatementTool(),
            PayMyTransactionTool.TheName => new PayMyTransactionTool(),
            GetMyPaymentReceiptTool.TheName => new GetMyPaymentReceiptTool(),
            GetPaymentReceiptTool.TheName => new GetPaymentReceiptTool(),
            SetTransactionRemindersPausedTool.TheName => new SetTransactionRemindersPausedTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName)),
        };

    private sealed class CallerAccessor(ClaimsPrincipal user) : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; } = user;
    }
}
