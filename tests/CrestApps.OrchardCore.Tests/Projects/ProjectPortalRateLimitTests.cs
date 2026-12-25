using System.Reflection;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules.Manifest;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Change order decisions in the client portal are held per signed-in user through Orchard Core's Rate Limits, as the
/// e-mailed approval decision page is held: the action carries a rate-limit group, the portal turns on Rate Limits, and
/// the group has a built-in limit.
/// </summary>
public sealed class ProjectPortalRateLimitTests
{
    private static readonly Assembly _module = typeof(ProjectPortalController).Assembly;

    [Fact]
    public void Portal_TurnsOnRateLimits()
    {
        // Act
        var feature = _module.GetCustomAttributes(typeof(FeatureAttribute), inherit: false)
            .Cast<FeatureAttribute>()
            .Single(attribute => attribute.Id == ProjectsConstants.Features.Portal);

        // Assert
        Assert.Contains(OrchardCoreFeatureIds.RateLimits, feature.Dependencies);
    }

    [Fact]
    public void ChangeOrderDecision_IsInARateLimitGroup_WithABuiltInLimit()
    {
        // Act
        var groups = typeof(ProjectPortalController).GetMethod(nameof(ProjectPortalController.Decide))!
            .GetCustomAttributes()
            .OfType<IRateLimitGroupMetadata>()
            .SelectMany(metadata => metadata.GroupNames)
            .ToList();

        // Assert
        var group = Assert.Single(groups);
        var services = new ServiceCollection();
        new PortalRateLimitsStartup().ConfigureServices(services);
        var limits = services.BuildServiceProvider().GetRequiredService<IOptions<RateLimitsOptions>>().Value;
        Assert.Contains(limits.GroupRateLimits, limit => limit.GroupName == group);
    }
}
