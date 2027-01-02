using System.Reflection;
using CrestApps.OrchardCore.Approvals.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules.Manifest;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Tests.Approvals;

/// <summary>
/// The e-mailed decision page takes anonymous calls, so it is held per visitor address like the professional services webhooks: both its
/// actions carry a rate-limit group, Approvals turns on Rate Limits, and the group has a built-in limit.
/// </summary>
public sealed class ApprovalDecisionLinkRateLimitTests
{
    private static readonly Assembly _module = typeof(ApprovalDecisionLinkController).Assembly;

    [Fact]
    public void Approvals_TurnsOnRateLimits()
    {
        // Act
        var feature = _module.GetCustomAttributes(typeof(FeatureAttribute), inherit: false)
            .Cast<FeatureAttribute>()
            .Single(attribute => attribute.Id == global::CrestApps.OrchardCore.Approvals.ApprovalsConstants.Features.Approvals && attribute.GetType() == typeof(FeatureAttribute));

        // Assert
        Assert.Contains(OrchardCoreFeatureIds.RateLimits, feature.Dependencies);
    }

    [Theory]
    [InlineData(nameof(ApprovalDecisionLinkController.Index))]
    [InlineData(nameof(ApprovalDecisionLinkController.IndexPost))]
    public void DecisionPage_IsInARateLimitGroup_HeldPerAddress(string action)
    {
        // Arrange
        var startup = _module.GetType("CrestApps.OrchardCore.Approvals.RateLimitsStartup");

        // Act
        var groups = typeof(ApprovalDecisionLinkController).GetMethod(action)!
            .GetCustomAttributes()
            .OfType<IRateLimitGroupMetadata>()
            .SelectMany(metadata => metadata.GroupNames)
            .ToList();

        // Assert
        var group = Assert.Single(groups);
        Assert.NotNull(startup);
        var services = new ServiceCollection();
        ((global::OrchardCore.Modules.StartupBase)Activator.CreateInstance(startup)).ConfigureServices(services);
        var limits = services.BuildServiceProvider().GetRequiredService<IOptions<RateLimitsOptions>>().Value;
        Assert.Contains(limits.GroupRateLimits, limit => limit.GroupName == group);
    }
}
