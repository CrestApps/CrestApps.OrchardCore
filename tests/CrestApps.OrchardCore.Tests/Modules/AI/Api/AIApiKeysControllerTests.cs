using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Controllers;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Api;

/// <summary>
/// Pins that deleting an API key is reported and recorded only when the key is gone.
/// </summary>
public sealed class AIApiKeysControllerTests
{
    /// <summary>
    /// Verifies that a key the store did not delete is reported as an error, with no record that says it was removed.
    /// </summary>
    [Theory]
    [InlineData(true, NotifyType.Success)]
    [InlineData(false, NotifyType.Error)]
    public async Task Delete_IsReportedAndRecorded_OnlyWhenTheKeyIsGone(bool deleted, NotifyType expected)
    {
        // Arrange
        var key = new AIApiKey { ItemId = "k1", Name = "Website", Roles = ["Editor"] };
        var store = new Mock<IAIApiKeyStore>();
        store.Setup(s => s.FindByIdAsync("k1", It.IsAny<CancellationToken>())).ReturnsAsync(key);
        store.Setup(s => s.DeleteAsync(key, It.IsAny<CancellationToken>())).ReturnsAsync(deleted);
        var notices = new List<NotifyType>();
        var notifier = new Mock<INotifier>();
        notifier.Setup(n => n.AddAsync(It.IsAny<NotifyType>(), It.IsAny<LocalizedHtmlString>()))
            .Callback((NotifyType type, LocalizedHtmlString _) => notices.Add(type))
            .Returns(ValueTask.CompletedTask);
        var changes = new List<AIToolAccessChangeRecord>();
        var sink = new Mock<IAIToolAccessChangeSink>();
        sink.Setup(s => s.RecordAsync(It.IsAny<AIToolAccessChangeRecord>(), It.IsAny<CancellationToken>()))
            .Callback((AIToolAccessChangeRecord change, CancellationToken _) => changes.Add(change))
            .Returns(Task.CompletedTask);
        using var services = new ServiceCollection().BuildServiceProvider();
        using var controller = new AIApiKeysController(
            store.Object,
            new FakeAuthorizationService((_, _) => true),
            Mock.Of<IUpdateModelAccessor>(),
            Mock.Of<IDisplayManager<AIApiKey>>(),
            notifier.Object,
            Mock.Of<IClock>(),
            new AIToolAccessChangeRecorder(sink.Object, new HttpContextAccessor(), services, NullLogger<AIToolAccessChangeRecorder>.Instance),
            new PassThroughHtmlLocalizer<AIApiKeysController>(),
            new PassThroughStringLocalizer<AIApiKeysController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        // Act
        var result = await controller.Delete("k1");

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal([expected], notices);
        Assert.Equal(deleted, changes.Count > 0);
        Assert.All(changes, change => Assert.Equal(AIToolAccessChangeTypes.Removed, change.Change));
    }
}
