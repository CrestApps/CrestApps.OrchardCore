using CrestApps.OrchardCore.DncRegistry.AI;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.FileStorage;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.DncRegistry.AITools;

/// <summary>
/// Importing a do-not-call list needs the permission to manage the lists and, when the numbers come from the media library,
/// the right to that file.
/// </summary>
public sealed class DncRegistryToolAccessTests
{
    [Theory]
    [InlineData("dnc/state-list.csv", "dnc/state-list.csv")]
    [InlineData("/media/dnc/state-list.csv", "dnc/state-list.csv")]
    [InlineData("private/none.csv", "private/none.csv")]
    public async Task AListFromTheMediaLibrary_NeedsTheRightToThatFile(string mediaPath, string checkedPath)
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["name"] = "State list", ["countryCode"] = "US", ["mediaPath"] = mediaPath };
        using var services = CreateServices((_, _) => true);
        using var withoutFolder = CreateServices((permission, resource) => permission.Name != "ManageMediaFolder" || resource is not string);
        using var withoutMedia = CreateServices((permission, _) => permission.Name != "ManageMediaContent");

        // Act
        var allowed = await AIToolAccessTestServices.DecideAsync(ImportLocalDncListTool.TheName, services, arguments);
        var folderRefused = await AIToolAccessTestServices.DecideAsync(ImportLocalDncListTool.TheName, withoutFolder, arguments);
        var mediaRefused = await AIToolAccessTestServices.DecideAsync(ImportLocalDncListTool.TheName, withoutMedia, arguments);

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.Contains(("ManageMediaFolder", (object)checkedPath), services.GetRequiredService<FakeAuthorizationService>().Checks);
        Assert.False(folderRefused.IsAllowed);
        Assert.False(mediaRefused.IsAllowed);
    }

    [Theory]
    [InlineData("ManageDncRegistrySettings", true)]
    [InlineData("ManageMediaFolder", false)]
    public async Task AListOfNumbers_NeedsOnlyToManageTheLists(string held, bool expected)
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["name"] = "Complaints", ["countryCode"] = "US", ["phoneNumbers"] = new[] { "+15550104455" } };
        using var services = CreateServices((permission, _) => permission.Name == held);

        // Act & Assert
        Assert.Equal(expected, (await AIToolAccessTestServices.DecideAsync(ImportLocalDncListTool.TheName, services, arguments)).IsAllowed);
    }

    private static ServiceProvider CreateServices(Func<Permission, object, bool> authorize)
    {
        var store = new Mock<IMediaFileStore>();
        store.Setup(value => value.GetFileInfoAsync("dnc/state-list.csv")).ReturnsAsync(Mock.Of<IFileStoreEntry>());

        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        services.AddSingleton(store.Object);

        return services.BuildServiceProvider();
    }
}
