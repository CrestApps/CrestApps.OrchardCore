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
    private static readonly string[] _features =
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

    // They ask for View content, which every signed-in user holds on a new site.
    private static readonly string[] _offeredToEverySignedInUser =
    [
        "ViewContentItemPolicy",
        "ViewContentItemVersionsPolicy",
        "ViewMenuPolicy",
        "ViewPublishedContentItemPolicy",
        "ViewTaxonomyPolicy",
    ];

    // Raise it when a change adds policies, so a feature that is left out above is noticed.
    private const int PolicyCount = 42;

    [Fact]
    public async Task EveryPolicy_CanBeCreated_AndOffersItsToolOnlyToThoseWhoMayUseIt()
    {
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();
        var tenant = await host.CreateTenantAsync(new ContactCenterTenantProfile
        {
            Id = "ai-tool-access-rules",
            ProviderProfile = "none",
            Features = _features,
        });

        await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            var tools = services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools.Values;
            var policyTypes = tools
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

                    if (await policy.CanOfferAsync(somebody) && !_offeredToEverySignedInUser.Contains(policyType.Name))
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
            Assert.True(policyTypes.Count == PolicyCount, $"{policyTypes.Count} policies: {string.Join(", ", policyTypes.Select(type => type.Name))}");
        });
    }
}
