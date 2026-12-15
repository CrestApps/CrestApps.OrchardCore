using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Permissions;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Controllers;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.PhoneNumbers.Verifications;

/// <summary>
/// The phone number verification records page re-queues records only for a valid request: no record, nothing selected
/// or no enabled provider leaves every record as it was, and only someone who may verify phone numbers re-queues any.
/// These tests pin the order the page checks and re-queues in, as it was before its code moved to
/// <see cref="PhoneNumberVerificationRecordsService"/>; the records are never read or saved, so the session is never
/// touched.
/// </summary>
public sealed class RecordsControllerTests
{
    private readonly Mock<YesSqlSession> _session = new();
    private readonly Mock<IPhoneNumberVerificationManager> _verificationManager = new();
    private readonly RecordingNotifier _notifier = new();

    public RecordsControllerTests()
    {
        _verificationManager.Setup(manager => manager.GetEnabledProvidersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PhoneNumberVerificationProviderDescriptor("Twilio")]);
    }

    /// <summary>
    /// Retrying no record is not found, and re-queues nothing.
    /// </summary>
    [Fact]
    public async Task Retry_WithoutARecord_IsNotFound_AndRequeuesNothing()
    {
        // Arrange
        var controller = CreateController(PhoneNumberVerificationsPermissions.VerifyPhoneNumbers);

        // Act
        var result = await controller.Retry(string.Empty, returnUrl: null);

        // Assert
        Assert.IsType<NotFoundResult>(result);
        _session.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Retrying a selection of no records warns, and re-queues nothing.
    /// </summary>
    [Fact]
    public async Task RetrySelected_WithNothingSelected_Warns_AndRequeuesNothing()
    {
        // Arrange
        var controller = CreateController(PhoneNumberVerificationsPermissions.VerifyPhoneNumbers);

        // Act
        var result = await controller.RetrySelected([], returnUrl: null);

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(NotifyType.Warning, Assert.Single(_notifier.Entries).Type);
        _session.VerifyNoOtherCalls();
    }

    /// <summary>
    /// With no verification provider enabled, a retry warns and re-queues nothing.
    /// </summary>
    [Fact]
    public async Task Retry_WhenNoProviderIsEnabled_Warns_AndRequeuesNothing()
    {
        // Arrange
        _verificationManager.Setup(manager => manager.GetEnabledProvidersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var controller = CreateController(PhoneNumberVerificationsPermissions.VerifyPhoneNumbers);

        // Act
        var single = await controller.Retry("contact-1", returnUrl: null);
        var selected = await controller.RetrySelected(["contact-1"], returnUrl: null);
        var allFailed = await controller.RetryAllFailed(q: null, returnUrl: null);

        // Assert
        Assert.IsType<RedirectToActionResult>(single);
        Assert.IsType<RedirectToActionResult>(selected);
        Assert.IsType<RedirectToActionResult>(allFailed);
        Assert.All(_notifier.Entries, entry => Assert.Equal(NotifyType.Warning, entry.Type));
        Assert.Equal(3, _notifier.Entries.Count);
        _session.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Someone who may only read the records can't re-queue any.
    /// </summary>
    [Fact]
    public async Task Retry_WithoutVerifyPhoneNumbers_IsForbidden_AndRequeuesNothing()
    {
        // Arrange
        var controller = CreateController(PhoneNumberVerificationsPermissions.RunPhoneNumberVerificationsReport);

        // Act
        var single = await controller.Retry("contact-1", returnUrl: null);
        var selected = await controller.RetrySelected(["contact-1"], returnUrl: null);
        var allFailed = await controller.RetryAllFailed(q: null, returnUrl: null);

        // Assert
        Assert.IsType<ForbidResult>(single);
        Assert.IsType<ForbidResult>(selected);
        Assert.IsType<ForbidResult>(allFailed);
        _session.VerifyNoOtherCalls();
    }

    private RecordsController CreateController(params Permission[] grants)
    {
        var records = new PhoneNumberVerificationRecordsService(_session.Object, Mock.Of<ISiteService>());

        // The shape factory, which only the records list uses, is passed as null.
        return new RecordsController(
            TestSecurity.Granting(grants),
            shapeFactory: null,
            Options.Create(new PagerOptions()),
            _notifier,
            _verificationManager.Object,
            records,
            new PassThroughStringLocalizer<RecordsController>(),
            new EchoHtmlLocalizer<RecordsController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("admin") } },
            Url = Mock.Of<IUrlHelper>(),
        };
    }
}
