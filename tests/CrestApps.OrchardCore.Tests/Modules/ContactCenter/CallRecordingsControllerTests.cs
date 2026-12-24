using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Controllers;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The call recordings page erases a recording only for a valid request: without a reason it shows the error on the
/// recording and erases nothing, and only someone who may delete call recordings erases one. These tests pin the order
/// the page checks and erases in, as it was before its code moved to <see cref="CallRecordingReader"/>: recording
/// governance, the media store and the recordings store are not touched until the request is valid.
/// </summary>
public sealed class CallRecordingsControllerTests
{
    private const string DisplayRouteName = "ContactCenterCallRecordingsDisplay";
    private const string IndexRouteName = "ContactCenterCallRecordingsIndex";

    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    private readonly Mock<ICallRecordingStore> _store = new();
    private readonly Mock<IRecordingAccessGovernanceService> _governance = new();
    private readonly Mock<IInteractionManager> _interactions = new();
    private readonly Mock<IRecordingMediaStore> _media = new();
    private readonly RecordingNotifier _notifier = new();
    private readonly CallRecording _recording = new()
    {
        ItemId = "recording-1",
        AgentUserId = "agent-1",
        StoredUtc = _now.AddDays(-1),
        StorageReference = "media-recording-1",
    };

    public CallRecordingsControllerTests()
    {
        _store.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id == _recording.ItemId ? _recording : null));

        // The media can be deleted, so a request that got past its checks would erase the recording.
        _media.Setup(store => store.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    /// <summary>
    /// An erasure without a reason shows the error on the recording, and erases nothing.
    /// </summary>
    [Fact]
    public async Task Erase_WithoutAReason_ShowsAnError_AndErasesNothing()
    {
        // Arrange
        var controller = CreateController(ContactCenterPermissions.ListenToAllCallRecordings, ContactCenterPermissions.DeleteCallRecordings);

        // Act
        var result = await controller.Erase("recording-1", "  ");

        // Assert
        Assert.Equal(DisplayRouteName, Assert.IsType<RedirectToRouteResult>(result).RouteName);
        Assert.Equal(NotifyType.Error, Assert.Single(_notifier.Entries).Type);
        AssertNothingErased();
    }

    /// <summary>
    /// Someone who may hear every call but not delete recordings can't erase one.
    /// </summary>
    [Fact]
    public async Task Erase_WithoutDeleteCallRecordings_IsForbidden_AndErasesNothing()
    {
        // Arrange
        var controller = CreateController(ContactCenterPermissions.ListenToAllCallRecordings);

        // Act
        var result = await controller.Erase("recording-1", "Customer asked");

        // Assert
        Assert.IsType<ForbidResult>(result);
        AssertNothingErased();
    }

    /// <summary>
    /// An erasure with a reason, by someone who may delete recordings, deletes the media and marks the recording once.
    /// </summary>
    [Fact]
    public async Task Erase_WithAReason_ErasesTheRecordingOnce()
    {
        // Arrange
        var controller = CreateController(ContactCenterPermissions.ListenToAllCallRecordings, ContactCenterPermissions.DeleteCallRecordings);

        // Act
        var result = await controller.Erase("recording-1", " Customer asked ");

        // Assert
        Assert.Equal(IndexRouteName, Assert.IsType<RedirectToRouteResult>(result).RouteName);
        Assert.Equal(_now, _recording.ErasedUtc);
        _media.Verify(store => store.DeleteAsync("media-recording-1", It.IsAny<CancellationToken>()), Times.Once);
        _store.Verify(store => store.UpdateAsync(_recording, It.IsAny<CancellationToken>()), Times.Once);
    }

    private void AssertNothingErased()
    {
        Assert.Null(_recording.ErasedUtc);
        _governance.Verify(service => service.EraseAsync(It.IsAny<string>(), It.IsAny<ContactCenterActor>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _media.Verify(store => store.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _store.Verify(store => store.UpdateAsync(It.IsAny<CallRecording>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private CallRecordingsController CreateController(params Permission[] grants)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        var authorization = TestSecurity.Granting(grants);
        var reader = new CallRecordingReader(_store.Object, _governance.Object, [], _interactions.Object, [_media.Object], clock.Object, NullLogger<CallRecordingReader>.Instance);

        // The services the erase action does not use are doubles that are never called.
        return new CallRecordingsController(
            _store.Object,
            authorization,
            reader,
            _interactions.Object,
            Mock.Of<IOmnichannelActivityManager>(),
            [_media.Object],
            new CallRecordingAccessEvaluator(authorization),
            new CallRecordingAgentNameResolver(Mock.Of<YesSqlSession>(), []),
            Mock.Of<IPhoneNumberService>(),
            [],
            Mock.Of<ISiteService>(),
            Mock.Of<ILocalClock>(),
            _notifier,
            NullLogger<CallRecordingsController>.Instance,
            new EchoHtmlLocalizer<CallRecordingsController>(),
            new PassThroughStringLocalizer<CallRecordingsController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("supervisor", "supervisor-1") } },
        };
    }
}
