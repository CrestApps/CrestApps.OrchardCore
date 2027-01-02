using System.Security.Claims;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Payroll.Controllers;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// What payroll's pages refuse is said on the page. Found by going through them in a browser: a pay run in a closed year
/// was "added" and then not found, and a filing could be marked as filed on a day to come, for good.
/// </summary>
public sealed class PayrollPageRefusalTests
{
    private const string EmployerId = "employer-1";

    [Fact]
    public async Task AddingAPayRun_TheServiceRefuses_ShowsWhy_AndSaysNothingWasAdded()
    {
        var run = new PayRun { ItemId = "run-1", EmployerId = EmployerId };
        var runs = new Mock<IPayRunManager>();
        var service = new Mock<IPayRunService>();
        var display = new Mock<IDisplayManager<PayRun>>();
        var updater = new Mock<IUpdateModelAccessor>();
        var notifier = new Mock<INotifier>();
        var refused = new PayRunResult();

        refused.Errors.Add("The employer's year 2026 is closed.");
        runs.Setup(manager => manager.NewAsync(It.IsAny<System.Text.Json.Nodes.JsonNode>(), It.IsAny<CancellationToken>())).ReturnsAsync(run);
        runs.Setup(manager => manager.ValidateAsync(run, It.IsAny<CancellationToken>())).ReturnsAsync(new ValidationResultDetails());
        service.Setup(value => value.OpenAsync(run, It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(refused);

        var controller = new PayRunsController(
            runs.Object,
            service.Object,
            inputs: null,
            Scope(),
            profileService: null,
            employers: null,
            schedules: null,
            codes: null,
            profiles: null,
            names: null,
            updater.Object,
            display.Object,
            filterDisplay: null,
            notifier.Object,
            new PassThroughHtmlLocalizer<PayRunsController>(),
            new PassThroughStringLocalizer<PayRunsController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("preparer") } },
        };

        updater.SetupGet(accessor => accessor.ModelUpdater).Returns(new CrestApps.OrchardCore.Tests.Taxation.Fakes.FakeUpdateModel(new object()));

        var result = await controller.CreatePost();

        Assert.IsType<ViewResult>(result);
        Assert.Equal("The employer's year 2026 is closed.", Assert.Single(controller.ModelState.Values.SelectMany(value => value.Errors)).ErrorMessage);
        Assert.Empty(notifier.Invocations);
    }

    [Theory]
    [InlineData("2027-01-03", false)]
    [InlineData("2027-01-02", true)]
    public async Task MarkingAFilingAsFiled_TakesNoDayToCome(string filedOn, bool taken)
    {
        var filing = new PayrollFiling { ItemId = "filing-1", EmployerId = EmployerId };
        var filings = new Mock<IPayrollFilingManager>();
        var service = new Mock<IPayrollFilingService>();
        var clock = new Mock<ILocalClock>();
        var notifier = new Mock<INotifier>();

        filings.Setup(manager => manager.FindByIdAsync(filing.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(filing);
        clock.Setup(value => value.GetLocalNowAsync()).ReturnsAsync(new DateTimeOffset(2027, 1, 2, 20, 0, 0, TimeSpan.FromHours(-8)));
        service
            .Setup(value => value.MarkFiledAsync(filing, It.IsAny<DateOnly>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayrollFilingResult { Filing = filing });

        var controller = new PayrollFilingsController(
            Mock.Of<ITaxLiabilityService>(),
            Mock.Of<ITaxDepositManager>(),
            filings.Object,
            service.Object,
            Mock.Of<IEmployerManager>(),
            Scope(),
            documents: null,
            clock.Object,
            notifier.Object,
            Mock.Of<IStringLocalizerFactory>(),
            picker: null,
            new PassThroughHtmlLocalizer<PayrollFilingsController>(),
            new PassThroughStringLocalizer<PayrollFilingsController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("filer") } },
        };

        await controller.MarkFiled(filing.ItemId, DateOnly.Parse(filedOn, System.Globalization.CultureInfo.InvariantCulture), null, false);

        service.Verify(value => value.MarkFiledAsync(filing, It.IsAny<DateOnly>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), taken ? Times.Once() : Times.Never());
        Assert.Contains(notifier.Invocations, invocation => Equals(invocation.Arguments[0], taken ? NotifyType.Success : NotifyType.Error));
    }

    private static IPayrollScopeService Scope()
    {
        var scope = new Mock<IPayrollScopeService>();

        scope.Setup(service => service.GetScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<Permission>(), It.IsAny<CancellationToken>())).ReturnsAsync(PayrollScope.Everyone);
        scope.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<Permission>(), EmployerId)).ReturnsAsync(true);

        return scope.Object;
    }
}
