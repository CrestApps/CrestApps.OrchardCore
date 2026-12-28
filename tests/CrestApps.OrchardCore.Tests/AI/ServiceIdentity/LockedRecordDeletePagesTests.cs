using CrestApps.Core.AI;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Controllers;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.AI.ServiceIdentity;

/// <summary>
/// The admin pages keep a tool instance or a connection that work uses which runs as a role the user may not choose, alone
/// and in a bulk delete: the name would be free for another record, which that work would then use.
/// </summary>
public sealed class LockedRecordDeletePagesTests
{
    private readonly List<string> _deleted = [];

    [Theory]
    [InlineData("Support", false)]
    [InlineData("Notifier", true)]
    public async Task AToolInstance_IsDeleted_OnlyWhenNoLockedWorkUsesIt(string roleName, bool deleted)
    {
        // Act
        await ToolInstances(roleName).Delete("crm");

        // Assert
        Assert.Equal(deleted, _deleted.Contains("crm"));
    }

    [Fact]
    public async Task ABulkDeleteOfToolInstances_KeepsTheLockedOnes()
    {
        // Act
        await ToolInstances("Support").IndexPost(new CatalogEntryOptions { BulkAction = CatalogEntryAction.Remove }, ["crm", "weather"]);

        // Assert
        Assert.Equal(["weather"], _deleted);
    }

    [Theory]
    [InlineData("Support", false)]
    [InlineData("Notifier", true)]
    public async Task AConnection_IsDeleted_OnlyWhenNoLockedWorkUsesIt(string roleName, bool deleted)
    {
        // Act
        await Connections(roleName).Delete("azure");

        // Assert
        Assert.Equal(deleted, _deleted.Contains("azure"));
    }

    [Fact]
    public async Task ABulkDeleteOfConnections_KeepsTheLockedOnes()
    {
        // Act
        await Connections("Support").IndexPost(new CatalogEntryOptions { BulkAction = CatalogEntryAction.Remove }, ["azure", "other"]);

        // Assert
        Assert.Equal(["other"], _deleted);
    }

    private AIToolInstancesController ToolInstances(string roleName)
    {
        var manager = new Mock<ISourceCatalogManager<AIToolInstance>>();
        manager
            .Setup(m => m.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(new AIToolInstance { ItemId = id, Name = id, Source = "http" }));
        manager
            .Setup(m => m.DeleteAsync(It.IsAny<AIToolInstance>(), It.IsAny<CancellationToken>()))
            .Returns((AIToolInstance instance, CancellationToken _) => Delete(instance.Name));

        return new AIToolInstancesController(
            manager.Object,
            new FakeAuthorizationService((_, _) => true),
            Mock.Of<IUpdateModelAccessor>(),
            Mock.Of<IDisplayManager<AIToolInstance>>(),
            Options.Create(new AIOptions()),
            Mock.Of<INotifier>(),
            HtmlLocalizer<AIToolInstancesController>(),
            new PassThroughStringLocalizer<AIToolInstancesController>())
        {
            ControllerContext = Context(roleName),
            Url = Mock.Of<IUrlHelper>(),
        };
    }

    private ProviderConnectionsController Connections(string roleName)
    {
        var manager = new Mock<INamedSourceCatalogManager<AIProviderConnection>>();
        manager
            .Setup(m => m.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(new AIProviderConnection { ItemId = id, Name = id, Source = "OpenAI" }));
        manager
            .Setup(m => m.DeleteAsync(It.IsAny<AIProviderConnection>(), It.IsAny<CancellationToken>()))
            .Returns((AIProviderConnection connection, CancellationToken _) => Delete(connection.Name));

        return new ProviderConnectionsController(
            Mock.Of<IAIProviderConnectionStore>(),
            manager.Object,
            new FakeAuthorizationService((_, _) => true),
            Mock.Of<IUpdateModelAccessor>(),
            Mock.Of<IShellReleaseManager>(),
            Mock.Of<IDisplayManager<AIProviderConnection>>(),
            Options.Create(new AIOptions()),
            Mock.Of<INotifier>(),
            HtmlLocalizer<ProviderConnectionsController>(),
            new PassThroughStringLocalizer<ProviderConnectionsController>())
        {
            ControllerContext = Context(roleName),
            Url = Mock.Of<IUrlHelper>(),
        };
    }

    private ValueTask<bool> Delete(string name)
    {
        _deleted.Add(name);

        return ValueTask.FromResult(true);
    }

    private static ControllerContext Context(string roleName)
        => new()
        {
            HttpContext = new DefaultHttpContext
            {
                User = AIServiceIdentityTests.Editor(),
                RequestServices = new ServiceCollection()
                    .AddSingleton<AIServiceIdentityRecordLock>(AIServiceIdentityRecordLockTests.Lock(roleName, AIServiceIdentityRecordLockTests.Profile()))
                    .BuildServiceProvider(),
            },
        };

    private static IHtmlLocalizer<T> HtmlLocalizer<T>()
    {
        var localizer = new Mock<IHtmlLocalizer<T>>();
        localizer.Setup(l => l[It.IsAny<string>()]).Returns((string name) => new LocalizedHtmlString(name, name));
        localizer.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string name, object[] _) => new LocalizedHtmlString(name, name));

        return localizer.Object;
    }
}
