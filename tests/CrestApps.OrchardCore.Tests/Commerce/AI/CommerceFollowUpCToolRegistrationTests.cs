using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.AI;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.AI;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.AI;
using CrestApps.OrchardCore.Classifieds;
using CrestApps.OrchardCore.Classifieds.AI;
using CrestApps.OrchardCore.Customers;
using CrestApps.OrchardCore.Customers.AI;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Marketplace;
using CrestApps.OrchardCore.Marketplace.AI;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The account, agreement, customer, listing and vendor tools of the follow-up to PR 1334 (issue #1412, M7 to M9) are
/// registered by a startup of the feature they belong to, which requires the AI Agent feature, with a title, a
/// description and a category, can be picked on a profile, and ask for approval as the issue's [A] marks say.
/// </summary>
public sealed class CommerceFollowUpCToolRegistrationTests
{
    public static TheoryData<Type, string, string, bool> Tools => new()
    {
        // M9. Accounts and agreements.
        { typeof(AccountRecordsAIToolsStartup), AccountsConstants.Feature, SaveAccountTool.TheName, false },
        { typeof(AccountRecordsAIToolsStartup), AccountsConstants.Feature, SetRecordAccountTool.TheName, false },
        { typeof(EmailDomainsAIToolsStartup), AccountsConstants.EmailDomainsFeature, SetAccountEmailDomainsTool.TheName, false },
        { typeof(AgreementToolsAIToolsStartup), AgreementsConstants.Features.Agreements, SaveAgreementTool.TheName, false },
        { typeof(AgreementToolsAIToolsStartup), AgreementsConstants.Features.Agreements, CloneAgreementTool.TheName, false },
        { typeof(AgreementToolsAIToolsStartup), AgreementsConstants.Features.Agreements, DeleteAgreementTool.TheName, true },

        // M7. My account.
        { typeof(MyAccountAIToolsStartup), CustomersConstants.Features.Customers, GetMyCustomerProfileTool.TheName, false },
        { typeof(MyAccountAIToolsStartup), CustomersConstants.Features.Customers, SaveMyCustomerProfileTool.TheName, false },
        { typeof(MyAccountAIToolsStartup), CustomersConstants.Features.Customers, SaveMyAddressTool.TheName, false },
        { typeof(MyAccountAIToolsStartup), CustomersConstants.Features.Customers, DeleteMyAddressTool.TheName, true },
        { typeof(MyBusinessAccountAIToolsStartup), B2BAccountsConstants.Feature, GetMyBusinessAccountTool.TheName, false },
        { typeof(MyBusinessAccountAIToolsStartup), B2BAccountsConstants.Feature, DecideMyBusinessOrderApprovalTool.TheName, true },
        { typeof(MyAccountMembersAIToolsStartup), AccountsConstants.MembersFeature, ListMyAccountMembersTool.TheName, false },
        { typeof(MyAccountMembersAIToolsStartup), AccountsConstants.MembersFeature, InviteMyAccountMemberTool.TheName, true },
        { typeof(MyAccountMembersAIToolsStartup), AccountsConstants.MembersFeature, RevokeMyAccountInvitationTool.TheName, false },
        { typeof(MyVendorAIToolsStartup), MarketplaceConstants.Feature, GetMyVendorAccountTool.TheName, false },
        { typeof(MyClassifiedsAIToolsStartup), ClassifiedsConstants.Feature, ListMyClassifiedsTool.TheName, false },
        { typeof(MyClassifiedsAIToolsStartup), ClassifiedsConstants.Feature, SaveMyClassifiedTool.TheName, false },
        { typeof(MyClassifiedsAIToolsStartup), ClassifiedsConstants.Feature, RenewMyClassifiedTool.TheName, true },
        { typeof(MyClassifiedsAIToolsStartup), ClassifiedsConstants.Feature, UpgradeMyClassifiedTool.TheName, false },

        // M8. Storefront shopper.
        { typeof(ClassifiedSearchAIToolsStartup), ClassifiedsConstants.Feature, SearchClassifiedsTool.TheName, false },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegisteredByItsFeature_WithItsTextsAndApproval(Type startupType, string featureId, string toolName, bool requiresApproval)
    {
        // Arrange
        var tools = GetTools(startupType);
        var required = startupType.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var feature = startupType.GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        // Act
        var found = tools.TryGetValue(toolName, out var tool);

        // Assert
        Assert.True(found, $"The tool '{toolName}' is not registered by {startupType.Name}.");
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.NotEqual(toolName, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.False(string.IsNullOrWhiteSpace(tool.Category));
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(featureId, feature.FeatureName);
    }

    private static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools(Type startupType)
    {
        var services = new ServiceCollection();
        var constructor = startupType.GetConstructors().Single();
        var arguments = constructor.GetParameters()
            .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
            .ToArray();

        ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
    }
}
