using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// The rules of the AI tools on a real tenant. A policy that cannot be created refuses every call of its tool, and the
/// unit tests give it the services it asks for, so only a tenant shows that the features register them.
/// </summary>
public sealed class AIToolAccessRuleActivationTests
{
    private static readonly string[] _agentFeatures =
    [
        "CrestApps.OrchardCore.AI.Agent",
        "CrestApps.OrchardCore.AI.Chat",
        "CrestApps.OrchardCore.AI.Memory.Elasticsearch",
        "CrestApps.OrchardCore.AI.ToolInstances",
        "CrestApps.OrchardCore.AI.WebCrawlers",
        "OrchardCore.ArchiveLater",
        "OrchardCore.AuditTrail",
        "OrchardCore.Autoroute",
        "OrchardCore.ContentLocalization",
        "OrchardCore.ContentTypes",
        "OrchardCore.Contents",
        "OrchardCore.DataLocalization",
        "OrchardCore.Flows",
        "OrchardCore.Localization",
        "OrchardCore.Media",
        "OrchardCore.Menu",
        "OrchardCore.PublishLater",
        "OrchardCore.Queries",
        "OrchardCore.Roles",
        "OrchardCore.Search",
        "OrchardCore.Taxonomies",
        "OrchardCore.Users",
        "OrchardCore.Users.CustomUserSettings",
        "OrchardCore.Users.2FA.AuthenticatorApp",
        "OrchardCore.Workflows",
    ];

    private static readonly string[] _businessFeatures =
    [
        "CrestApps.OrchardCore.AI.Agent",
        "CrestApps.OrchardCore.Accounts.B2B",
        "CrestApps.OrchardCore.Accounts.Locations",
        "CrestApps.OrchardCore.Accounts.Members",
        "CrestApps.OrchardCore.Accounts.Team",
        "CrestApps.OrchardCore.Agreements.Invoicing",
        "CrestApps.OrchardCore.Approvals",
        "CrestApps.OrchardCore.Calendars",
        "CrestApps.OrchardCore.Calendars.Teams",
        "CrestApps.OrchardCore.ContactCenter.Agents",
        "CrestApps.OrchardCore.ContactCenter.BusinessHours",
        "CrestApps.OrchardCore.ContactCenter.Dialer",
        "CrestApps.OrchardCore.ContactCenter.EntryPoints",
        "CrestApps.OrchardCore.ContactCenter.InboundVoice",
        "CrestApps.OrchardCore.ContactCenter.Queues",
        "CrestApps.OrchardCore.ContactCenter.Recording",
        "CrestApps.OrchardCore.ContactCenter.Supervision",
        "CrestApps.OrchardCore.ContentAccessControl",
        "CrestApps.OrchardCore.ContentTransfer",
        "CrestApps.OrchardCore.DncRegistry.Local",
        "CrestApps.OrchardCore.Geo",
        "CrestApps.OrchardCore.Invoicing",
        "CrestApps.OrchardCore.Invoicing.Billing",
        "CrestApps.OrchardCore.Invoicing.Estimates",
        "CrestApps.OrchardCore.KnowledgeBase",
        "CrestApps.OrchardCore.Omnichannel.ChannelEndpoints",
        "CrestApps.OrchardCore.Omnichannel.Crm",
        "CrestApps.OrchardCore.Omnichannel.Managements",
        "CrestApps.OrchardCore.Omnichannel.Messaging",
        "CrestApps.OrchardCore.Orders",
        "CrestApps.OrchardCore.Payroll.AI",
        "CrestApps.OrchardCore.Products",
        "CrestApps.OrchardCore.Reports.Builder",
        "CrestApps.OrchardCore.Reports.Subscriptions",
        "CrestApps.OrchardCore.Seo",
        "CrestApps.OrchardCore.ServiceLevels",
        "CrestApps.OrchardCore.Skills",
        "CrestApps.OrchardCore.Staff",
        "CrestApps.OrchardCore.Surveys.AI",
        "CrestApps.OrchardCore.Tickets",
        "CrestApps.OrchardCore.Tickets.Approvals",
        "CrestApps.OrchardCore.TimeTracker",
        "CrestApps.OrchardCore.Timeline",
        "CrestApps.OrchardCore.Users",
        "CrestApps.OrchardCore.Users.Avatars",
        "CrestApps.OrchardCore.Users.DisplayName",
        "CrestApps.OrchardCore.WorkOrders",
        "CrestApps.OrchardCore.WorkOrders.Agreements",
        "CrestApps.OrchardCore.Workforce.Adherence",
        "CrestApps.OrchardCore.Workforce.Intraday",
        "CrestApps.OrchardCore.Workforce.LaborRules",
        "CrestApps.OrchardCore.Workforce.Portal",
        "CrestApps.OrchardCore.Workforce.ShiftPlanning",
        "CrestApps.OrchardCore.Workforce.TimeClock",
        "CrestApps.OrchardCore.Workforce.TimeOff",
    ];

    // They ask for View content, which every signed-in user holds on a new site.
    private static readonly string[] _offeredToEverySignedInUser =
    [
        "LinkContentItemPolicy",
        "ViewContentItemPolicy",
        "ViewContentItemVersionsPolicy",
        "ViewMenuPolicy",
        "ViewPublishedContentItemPolicy",
        "ViewTaxonomyPolicy",
    ];

    public static TheoryData<string, string[], int, bool> Tenants => new()
    {
        // The numbers rise with each policy that is added, so a feature that is left out above is noticed.
        { "ai-agent-tool-rules", _agentFeatures, 50, true },
        // Some of these features create their tables with a recipe that needs a request, which this host does not have, so
        // this tenant only shows that the policies can be created.
        { "business-tool-rules", _businessFeatures, 122, false },
    };

    [Theory]
    [MemberData(nameof(Tenants))]
    public async Task EveryPolicy_CanBeCreated_AndOffersItsToolOnlyToThoseWhoMayUseIt(string tenantId, string[] features, int policyCount, bool hasEveryTable)
    {
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(new ContactCenterTenantProfile
        {
            Id = tenantId,
            ProviderProfile = "none",
            Features = features,
        });

        await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            var options = services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;

            Assert.Empty(options.GetToolsWithoutAccessRule());

            var policyTypes = options.Tools.Values
                .Select(tool => tool.AccessRule?.PolicyType)
                .Where(type => type is not null)
                .Distinct()
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToList();

            var somebody = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "somebody")], "test"));
            var problems = new List<string>();

            foreach (var policyType in policyTypes)
            {
                try
                {
                    var policy = Assert.IsType<AIToolPermissionPolicy>(ActivatorUtilities.GetServiceOrCreateInstance(services, policyType), exactMatch: false);

                    if (hasEveryTable && await policy.CanOfferAsync(somebody) && !_offeredToEverySignedInUser.Contains(policyType.Name))
                    {
                        problems.Add($"{policyType.Name} offers its tool to a user without permissions.");
                    }
                }
                catch (Exception ex) when (ex is not Xunit.Sdk.XunitException)
                {
                    problems.Add($"{policyType.Name}: {ex.Message}");
                }
            }

            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
            Assert.True(policyTypes.Count == policyCount, $"{policyTypes.Count} policies: {string.Join(", ", policyTypes.Select(type => type.Name))}");
        });
    }
}
