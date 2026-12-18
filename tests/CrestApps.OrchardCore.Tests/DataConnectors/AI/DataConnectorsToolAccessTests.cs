using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.AI;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.DataConnectors.AI;

/// <summary>
/// Who may call the data set tools whose rule depends on the data set: the preview of its rows asks for what its admin
/// page asks for.
/// </summary>
public sealed class DataConnectorsToolAccessTests
{
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task PreviewingADataSet_NeedsToManageDataSets_AndToReadThatOne(bool mayManage, bool mayRead, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) =>
            (permission.Name == DataConnectorPermissions.ManageConnectedDataSets.Name && mayManage) ||
            (permission.Name == DataConnectorPermissions.CreateReadPermission("Sales").Name && mayRead));

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(PreviewConnectedDataSetTool.TheName, services, new() { ["id"] = "sales" });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task PreviewingADataSetThatDoesNotExist_IsLeftToTheTool()
    {
        // Arrange
        using var services = CreateServices((permission, _) => permission.Name == DataConnectorPermissions.ManageConnectedDataSets.Name);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(PreviewConnectedDataSetTool.TheName, services, new() { ["id"] = "missing" });

        // Assert
        Assert.True(decision.IsAllowed);
    }

    private static ServiceProvider CreateServices(Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize)
    {
        var store = new Mock<IConnectedDataSetStore>();
        store.Setup(dataSets => dataSets.FindByIdAsync("sales", It.IsAny<CancellationToken>())).ReturnsAsync(new ConnectedDataSet { Name = "Sales", DisplayText = "Sales" });

        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        services.AddSingleton(store.Object);

        return services.BuildServiceProvider();
    }
}
