using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.ServiceLevels.AI;
using CrestApps.OrchardCore.ServiceLevels.AI.Access;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.ServiceLevels.AI;

/// <summary>
/// The service-level timers of one record are for who manages the policies, and for who may see that record.
/// </summary>
public sealed class ServiceLevelToolAccessTests
{
    [Theory]
    [InlineData("Ticket", "t-1", true)]
    [InlineData("ticket", "t-1", true)]
    [InlineData("Ticket", "t-2", false)]
    [InlineData("WorkOrder", "t-1", false)]
    [InlineData(null, "t-1", false)]
    [InlineData("Ticket", null, false)]
    public async Task TheTimersOfARecord_AreForWhoMaySeeIt(string kind, string id, bool expected)
    {
        // Act
        var decision = await DecideAsync(kind, id, "AccessAdminPanel");

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task WhoManagesThePolicies_SeesTheTimersOfEveryRecord()
    {
        // Act & Assert
        Assert.True((await DecideAsync("WorkOrder", "w-1", "ManageServiceLevelPolicies")).IsAllowed);
    }

    [Theory]
    [InlineData("AccessAdminPanel", true)]
    [InlineData("ManageServiceLevelPolicies", true)]
    [InlineData("SomethingElse", false)]
    public async Task AUserOfTheAdmin_MayPickTheTool(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices(held);
        var policy = ActivatorUtilities.CreateInstance<ServiceLevelTimersPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    private static async Task<AIToolAccessDecision> DecideAsync(string kind, string id, string held)
    {
        using var services = CreateServices(held);

        return await AIToolAccessTestServices.DecideAsync(GetServiceLevelTimersTool.TheName, services, new() { ["recordKind"] = kind, ["recordId"] = id });
    }

    private static ServiceProvider CreateServices(string held)
    {
        var tickets = new Mock<IServiceLevelTimerAccessProvider>();
        tickets.SetupGet(provider => provider.SubjectKind).Returns("Ticket");
        tickets.Setup(provider => provider.GetVisibleAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClaimsPrincipal _, IReadOnlyCollection<string> ids, CancellationToken _) => ids.Where(id => id == "t-1").ToHashSet(StringComparer.Ordinal));

        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => permission.Name == held);
        services.AddSingleton(tickets.Object);

        return services.BuildServiceProvider();
    }
}
