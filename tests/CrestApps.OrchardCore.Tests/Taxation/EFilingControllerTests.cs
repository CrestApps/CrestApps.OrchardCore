using System.Security.Claims;
using CrestApps.OrchardCore.Taxation.Controllers;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// What the page says after a document is filed. TaxBandits refused a California return for its account number, and the
/// page said in green that the submission had been sent.
/// </summary>
public sealed class EFilingControllerTests
{
    [Theory]
    [InlineData(EFileSubmissionStatus.Failed, true, NotifyType.Error)]
    [InlineData(EFileSubmissionStatus.Failed, false, NotifyType.Error)]
    [InlineData(EFileSubmissionStatus.Submitted, true, NotifyType.Success)]
    [InlineData(EFileSubmissionStatus.Submitted, false, NotifyType.Success)]
    public async Task Submitting_IsASuccessOnlyWhenTheFileLeft(EFileSubmissionStatus status, bool isTest, NotifyType expected)
    {
        var target = new EFileTarget { Type = "Test", Id = "1", Url = "~/Admin/test" };
        var eFiling = new Mock<IEFilingService>();
        var provider = new Mock<IEFileTargetProvider>();
        var notifier = new Mock<INotifier>();
        var url = new Mock<IUrlHelper>();

        eFiling.Setup(service => service.FindTargetAsync(target.Type, target.Id, It.IsAny<CancellationToken>())).ReturnsAsync(target);
        eFiling
            .Setup(service => service.SubmitAsync(It.IsAny<EFileSubmissionRequest>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EFilingResult { Submission = new EFileSubmission { Status = status, IsTest = isTest } });
        provider.SetupGet(value => value.TargetType).Returns(target.Type);
        provider.Setup(value => value.CanFileAsync(It.IsAny<ClaimsPrincipal>(), target)).ReturnsAsync(true);
        url.Setup(helper => helper.Content(target.Url)).Returns("/Admin/test");

        var httpContext = new DefaultHttpContext { User = TestSecurity.User("filer") };
        var controller = new EFilingController(
            eFiling.Object,
            Mock.Of<IEFileSubmissionManager>(),
            [provider.Object],
            Mock.Of<IDisplayManager<EFileSubmissionRequest>>(),
            Mock.Of<IUpdateModelAccessor>(),
            notifier.Object,
            Mock.Of<global::YesSql.ISession>(),
            NullLogger<EFilingController>.Instance,
            new PassThroughHtmlLocalizer<EFilingController>(),
            new PassThroughStringLocalizer<EFilingController>())
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
            Url = url.Object,
        };

        Assert.IsType<LocalRedirectResult>(await controller.Submit(target.Type, target.Id));
        Assert.Equal(expected, Assert.Single(notifier.Invocations).Arguments[0]);
    }
}
