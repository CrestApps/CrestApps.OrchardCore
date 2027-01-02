using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.Subscriptions.PlanChanges;

/// <summary>
/// What a change of plan means for the site that was bought with it: a limit that is below what is used stops growth and
/// takes nothing away, and the subscriber reads so before they agree.
/// </summary>
public sealed class SoldSitePlanChangeRuleTests
{
    private readonly Mock<IChildTenantProvisioner> _provisioner = new();
    private readonly Mock<ITenantProvisioningJobStore> _jobs = new();
    private readonly SoldSitePlanChangeRule _rule;

    public SoldSitePlanChangeRuleTests()
    {
        _rule = new SoldSitePlanChangeRule(
            new SoldChildTenants([_provisioner.Object], new ShellSettings { Name = "seller" }),
            _jobs.Object,
            new PassThroughStringLocalizer<SoldSitePlanChangeRule>());
        _jobs.Setup(jobs => jobs.FindByIdAsync("job-1", It.IsAny<CancellationToken>())).ReturnsAsync(new TenantProvisioningJob { ItemId = "job-1", CheckoutSessionId = "session-1" });
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ASiteThatIsStillBeingMade_KeepsItsPlanForNow()
    {
        var site = Plan("TrainingBusiness");

        Assert.Equal(SubscriptionPlanChangeProblem.NotReady, await _rule.CheckAsync(new Subscription(), site, Token));
        Assert.Equal(SubscriptionPlanChangeProblem.None, await _rule.CheckAsync(WithSite(), site, Token));
        Assert.Equal(SubscriptionPlanChangeProblem.None, await _rule.CheckAsync(new Subscription(), Plan(recipe: null), Token));
    }

    [Theory]
    [InlineData("TrainingBusiness", "trainingbusiness", true)]
    [InlineData("TrainingBusiness", "Blank", false)]
    [InlineData("TrainingBusiness", null, false)]
    [InlineData(null, null, true)]
    public void AnotherPlan_MakesTheSameKindOfSite(string current, string target, bool allowed)
        => Assert.Equal(allowed, _rule.Allows(Plan(current), Plan(target)));

    [Fact]
    public async Task ALimitBelowWhatIsUsed_SaysWhatStopsGrowing()
    {
        // Arrange
        _provisioner
            .Setup(provisioner => provisioner.FindByCreationKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChildTenantInfo
            {
                Entry = new ChildTenantEntry
                {
                    EntryId = "entry-1",
                    Plan = new ChildTenantPlan { Limits = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { ["Users"] = 50, ["Learners"] = 500, ["Courses"] = 10 } },
                },
            });
        _provisioner
            .Setup(provisioner => provisioner.GetUsageAsync("entry-1", It.IsAny<IReadOnlyCollection<KeyValuePair<string, long>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChildTenantUsage("Users", "People", null, "40") { Amount = 40 },
                new ChildTenantUsage("Learners", "Learners", null, "120") { Amount = 120 },
                new ChildTenantUsage("Courses", "Courses", null, "3") { Amount = 3 },
            ]);

        // Act
        var notes = await _rule.DescribeAsync(WithSite(), Plan("TrainingBusiness"), Plan("TrainingBusiness", ("Users", 10), ("Learners", 1000), ("Courses", 5)), Token);

        // Assert
        Assert.Equal(
            [
                (SubscriptionPlanChangeNoteKind.Loss, "Courses: 5. Now: 10."),
                (SubscriptionPlanChangeNoteKind.Gain, "Learners: 1,000. Now: 500."),
                (SubscriptionPlanChangeNoteKind.StopsGrowing, "People: you use 40, and the new plan includes 10. You keep what you have, and can't add more."),
            ],
            notes.Select(note => (note.Kind, note.Text)).ToArray());
    }

    private static Subscription WithSite()
    {
        var subscription = new Subscription { ItemId = "subscription-1" };

        subscription.Entitlements.Add(new SubscriptionEntitlement
        {
            Kind = SubscriptionConstants.EntitlementKinds.Tenant,
            Value = "riverside",
            Data = new Dictionary<string, string> { [SubscriptionConstants.EntitlementData.ProvisioningJobId] = "job-1" },
        });

        return subscription;
    }

    private static ContentItem Plan(string recipe, params (string Kind, long Limit)[] limits)
    {
        var plan = new ContentItem { ContentItemId = "plan", ContentItemVersionId = "v1", DisplayText = "Plan" };

        if (recipe is not null)
        {
            plan.Apply(nameof(TenantOnboardingPart), new TenantOnboardingPart { RecipeName = recipe, Limits = limits.ToDictionary(limit => limit.Kind, limit => limit.Limit) });
        }

        return plan;
    }
}
