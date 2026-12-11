using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.TimeTracker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The invoicing tools added for estimates, recurring billing, invoice changes and the customer's own invoices are
/// registered by the startup of their feature, which requires the AI Agent feature, ask for approval where they delete,
/// e-mail or issue, and sit on the estimates, billing, invoicing and my-billing agents, each at most 20 tools. The
/// invoicing agent no longer carries the record tools, the estimate tools or the recurring plan tools.
/// </summary>
public sealed class InvoicingAgentsRegistrationTests
{
    public static TheoryData<Type, string, bool> Tools => new()
    {
        { typeof(InvoiceChangeAIToolsStartup), UpdateDraftInvoiceTool.TheName, false },
        { typeof(InvoiceChangeAIToolsStartup), DeleteDraftInvoiceTool.TheName, true },
        { typeof(InvoiceChangeAIToolsStartup), ReviseInvoiceTool.TheName, false },
        { typeof(InvoiceChangeAIToolsStartup), ReinstateInvoiceTool.TheName, false },
        { typeof(InvoiceChangeAIToolsStartup), DeleteDraftCreditNoteTool.TheName, true },
        { typeof(InvoiceChangeAIToolsStartup), RequestInvoiceDepositTool.TheName, false },
        { typeof(InvoiceChangeAIToolsStartup), DeductInvoiceDepositTool.TheName, false },
        { typeof(InvoiceCollectionsWorkAIToolsStartup), GetCustomerStatementTool.TheName, false },
        { typeof(InvoiceCollectionsWorkAIToolsStartup), AssessLateFeeTool.TheName, true },
        { typeof(BillingWorkAIToolsStartup), AddBillableChargesToInvoiceTool.TheName, false },
        { typeof(BillingWorkAIToolsStartup), GetMeterUsageTool.TheName, false },
        { typeof(BillingWorkAIToolsStartup), RecordMeterUsageTool.TheName, false },
        { typeof(TimeBillingAIToolsStartup), AddTimeToInvoiceTool.TheName, false },
        { typeof(MyInvoicesAIToolsStartup), ListMyInvoicesTool.TheName, false },
        { typeof(MyInvoicesAIToolsStartup), GetMyInvoiceTool.TheName, false },
        { typeof(MyInvoicesAIToolsStartup), PayMyInvoicesTool.TheName, false },
        { typeof(InvoicingAIToolsStartup), SendInvoiceReminderTool.ToolName, true },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegistered_WithItsTextsAndApproval(Type startupType, string toolName, bool requiresApproval)
    {
        // Act
        var tools = Register(startupType).GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var required = startupType.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var feature = startupType.GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();
        var expectedFeature = startupType == typeof(InvoiceCollectionsWorkAIToolsStartup)
            ? InvoicingConstants.Features.Collections
            : startupType == typeof(BillingWorkAIToolsStartup) || startupType == typeof(TimeBillingAIToolsStartup)
                ? InvoicingConstants.Features.Billing
                : InvoicingConstants.Features.Area;

        // Assert
        Assert.Equal(expectedFeature, feature.FeatureName);
        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Invoicing", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
    }

    [Fact]
    public void AddTimeToInvoice_NeedsTheTimeTracker()
    {
        // Act
        var required = typeof(TimeBillingAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        Assert.Contains(TimeTrackerConstants.Features.TimeTracker, required.RequiredFeatureNames);
    }

    [Fact]
    public void EstimateAndPlanKinds_NameTheirSaveAndDeleteTools()
    {
        // Act
        var kinds = Register(typeof(EstimateAIToolsStartup), typeof(RecurringPlanAIToolsStartup)).GetRequiredService<IOptions<AIRecordKindOptions>>().Value.Kinds;

        // Assert
        Assert.Equal((UpdateDraftEstimateTool.TheName, DeleteDraftEstimateTool.TheName), (kinds["estimate"].SaveToolName, kinds["estimate"].DeleteToolName));
        Assert.Equal((SaveRecurringInvoicePlanTool.TheName, DeleteRecurringPlanTool.TheName), (kinds["recurringInvoicePlan"].SaveToolName, kinds["recurringInvoicePlan"].DeleteToolName));
    }

    [Fact]
    public void TheAgents_SplitTheInvoicingWork_EachWithAtMostTwentyTools()
    {
        // Act
        var agents = Register(typeof(AIAgentStartup), typeof(EstimatesAgentStartup), typeof(BillingAgentStartup), typeof(MyBillingAgentStartup)).GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents;
        var invoicing = agents[AIAgentStartup.AgentName];
        var estimates = agents[EstimatesAgentStartup.AgentName];
        var billing = agents[BillingAgentStartup.AgentName];
        var myBilling = agents[MyBillingAgentStartup.AgentName];

        // Assert
        Assert.All(new[] { invoicing, estimates, billing, myBilling }, agent => Assert.InRange(agent.ToolNames.Count, 1, 20));
        Assert.DoesNotContain("listRecords", invoicing.ToolNames);
        Assert.DoesNotContain(DraftEstimateTool.TheName, invoicing.ToolNames);
        Assert.DoesNotContain(PauseOrResumeRecurringPlanTool.TheName, invoicing.ToolNames);
        Assert.Contains(UpdateDraftInvoiceTool.TheName, invoicing.ToolNames);
        Assert.Contains(CancelEstimateTool.TheName, estimates.ToolNames);
        Assert.Contains(PauseOrResumeRecurringPlanTool.TheName, billing.ToolNames);
        Assert.Contains("saveRecord", billing.ToolNames);

        foreach (var kind in new[] { "billableItem", "usageMeter", "lateFeePolicy", "recurringInvoicePlan" })
        {
            Assert.Contains(kind, billing.Instructions);
        }

        Assert.Contains("listMySurveyResponses", myBilling.ToolNames);
        Assert.Contains(PayMyInvoicesTool.TheName, myBilling.ToolNames);
    }

    private static ServiceProvider Register(params Type[] startupTypes)
    {
        var services = new ServiceCollection();

        foreach (var type in startupTypes)
        {
            var constructor = type.GetConstructors().Single();
            var arguments = constructor.GetParameters()
                .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
                .ToArray();

            ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);
        }

        return services.BuildServiceProvider();
    }
}
