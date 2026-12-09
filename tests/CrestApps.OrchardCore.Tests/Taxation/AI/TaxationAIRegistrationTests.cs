using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Agent.RecordTools;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.AI;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.Records;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Taxation.AI;

/// <summary>
/// The Taxation AI tools are registered by the startup of the feature they belong to, which requires the AI Agent feature,
/// with a Title Case title, a description and the Taxation category, can be picked on a profile, and ask for approval
/// where the page confirms or the change can't be undone: marking filed, amending, removing a payment, deleting a draft,
/// e-filing and recording the agency's answer. The tax-filing agent carries them, and the sales tax registrations are a
/// record kind whose registration number is a secret.
/// </summary>
public sealed class TaxationAIRegistrationTests
{
    public static TheoryData<string, bool> Tools => new()
    {
        { ListTaxReturnPeriodsTool.TheName, false },
        { GetTaxReturnTool.TheName, false },
        { PrepareTaxReturnTool.TheName, false },
        { SetTaxReturnReadyTool.TheName, false },
        { MarkTaxReturnFiledTool.TheName, true },
        { AmendTaxReturnTool.TheName, true },
        { RecordTaxReturnPaymentTool.TheName, false },
        { RemoveTaxReturnPaymentTool.TheName, true },
        { DeleteTaxReturnTool.TheName, true },
        { SubmitTaxReturnEFilingTool.TheName, true },
        { CheckEFilingStatusTool.TheName, false },
        { RecordEFilingAnswerTool.TheName, true },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegisteredWithItsTextsAndApproval(string toolName, bool requiresApproval)
    {
        // Act
        var tools = Register(typeof(TaxReturnsAIToolsStartup), typeof(EFilingAIToolsStartup)).GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;

        // Assert
        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.True(char.IsUpper(tool.Title[0]) && tool.Title.Split(' ').Where(word => word.Length > 3).All(word => char.IsUpper(word[0])), $"'{tool.Title}' is not Title Case.");
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Taxation", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
    }

    [Theory]
    [InlineData(typeof(TaxReturnsAIToolsStartup), TaxationConstants.Feature.Returns)]
    [InlineData(typeof(EFilingAIToolsStartup), TaxationConstants.Feature.EFiling)]
    [InlineData(typeof(TaxRegistrationsAIToolsStartup), TaxationConstants.Feature.Taxation)]
    [InlineData(typeof(TaxFilingAgentStartup), TaxationConstants.Feature.Returns)]
    public void EachStartup_IsForItsFeature_WhenTheAIAgentFeatureIsOn(Type startupType, string featureId)
    {
        // Act
        var required = startupType.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var feature = startupType.GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        // Assert
        Assert.Equal(AIFeatureIds.Agent, Assert.Single(required.RequiredFeatureNames));
        Assert.Equal(featureId, feature.FeatureName);
    }

    [Fact]
    public void TaxFilingAgent_CarriesTheReturnAndEFilingTools_AndTheRecordTools()
    {
        // Act
        var agent = Register(typeof(TaxFilingAgentStartup)).GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents[TaxFilingAgentStartup.AgentName];

        // Assert
        Assert.Equal(16, agent.ToolNames.Count);
        Assert.Contains(SubmitTaxReturnEFilingTool.TheName, agent.ToolNames);
        Assert.Contains("saveRecord", agent.ToolNames);
        Assert.Contains("salesTaxRegistration", agent.Instructions);
        Assert.Equal("Tax Filing Agent", agent.DisplayText);
    }

    [Fact]
    public void SalesTaxRegistrationKind_IsWritable_WithItsNumberAsASecret()
    {
        // Act
        var kind = Register(typeof(TaxRegistrationsAIToolsStartup)).GetRequiredService<IOptions<AIRecordKindOptions>>().Value.Kinds[TaxRegistrationsAIToolsStartup.KindName];

        // Assert
        Assert.Equal(typeof(MerchantTaxRegistration), kind.RecordType);
        Assert.True(kind.CanWrite);
        Assert.Equal(TaxationPermissions.ManageTaxation.Name, kind.Permission.Name);
        Assert.Contains("RegistrationNumber", kind.SecretFields);
    }

    [Fact]
    public async Task DeleteRecord_KeepsASalesTaxRegistrationWithReturns()
    {
        // Arrange
        var registrations = new InMemoryRecordManager<MerchantTaxRegistration>();
        registrations.Items.Add(new MerchantTaxRegistration { ItemId = "registration-1", Name = "Michigan sales tax", RegistrationNumber = "MI-0001" });

        var returns = new Mock<ITaxReturnManager>();
        returns.Setup(manager => manager.HasReturnsAsync("registration-1", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var services = AgentToolTestContext.CreateServices();
        services.AddLogging();
        services.AddScoped<AIRecordScopeChanges>();
        services.AddSingleton<ICatalogManager<MerchantTaxRegistration>>(registrations);
        services.AddSingleton(returns.Object);
        new TaxRegistrationsAIToolsStartup(new PassThroughStringLocalizer<TaxRegistrationsAIToolsStartup>()).ConfigureServices(services);

        await using var provider = services.BuildServiceProvider();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteRecordTool(RecordToolHarness.Kinds(provider)), provider, new()
        {
            ["kind"] = TaxRegistrationsAIToolsStartup.KindName,
            ["ids"] = new[] { "registration-1" },
        });

        // Assert
        Assert.Contains("make it inactive instead", result);
        Assert.Empty(registrations.Deleted);
        Assert.DoesNotContain("MI-0001", result);
    }

    private static ServiceProvider Register(params Type[] startupTypes)
    {
        var services = new ServiceCollection();

        foreach (var type in startupTypes)
        {
            var constructor = type.GetConstructors().Single();
            var localizer = Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(type));

            ((StartupBase)constructor.Invoke([localizer])).ConfigureServices(services);
        }

        return services.BuildServiceProvider();
    }
}
