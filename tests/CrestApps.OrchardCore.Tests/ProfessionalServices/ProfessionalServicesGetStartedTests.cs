using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.ProfessionalServices.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// The Get Started checklist: each item is done once the record it asks for exists, and links to the page that makes it.
/// </summary>
public sealed class ProfessionalServicesGetStartedTests
{
    [Fact]
    public async Task Checklist_ItemDone_WhenRecordExists()
    {
        // Arrange
        var schedules = new List<BusinessHoursSchedule>();
        var catalog = new Mock<ICatalog<BusinessHoursSchedule>>();
        catalog.Setup(c => c.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IReadOnlyCollection<BusinessHoursSchedule>>([.. schedules]));

        var checklist = new ProfessionalServicesChecklist([new BusinessHoursChecklistStep(catalog.Object, RecipeRoundTrip.Localizer<BusinessHoursChecklistStep>())]);
        var url = Url();

        // Act
        var before = await checklist.BuildAsync(url, TestContext.Current.CancellationToken);
        schedules.Add(new BusinessHoursSchedule { ItemId = "hours-1", Name = "Business hours", Enabled = true });
        var after = await checklist.BuildAsync(url, TestContext.Current.CancellationToken);

        // Assert
        var item = Assert.Single(before);
        Assert.False(item.IsDone);
        Assert.Equal("/admin/BusinessHoursSchedulesIndex", item.Url);
        Assert.True(Assert.Single(after).IsDone);
    }

    [Fact]
    public async Task Checklist_DisabledSchedule_NotDone()
    {
        // Arrange
        var catalog = new Mock<ICatalog<BusinessHoursSchedule>>();
        catalog.Setup(c => c.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IReadOnlyCollection<BusinessHoursSchedule>>([new BusinessHoursSchedule { ItemId = "hours-1", Name = "Old", Enabled = false }]));

        var checklist = new ProfessionalServicesChecklist([new BusinessHoursChecklistStep(catalog.Object, RecipeRoundTrip.Localizer<BusinessHoursChecklistStep>())]);

        // Act
        var items = await checklist.BuildAsync(Url(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(Assert.Single(items).IsDone);
    }

    [Fact]
    public async Task Checklist_FollowsTheStepsOrder()
    {
        // Arrange
        var first = Step("first", 10);
        var second = Step("second", 20);
        var checklist = new ProfessionalServicesChecklist([second, first]);

        // Act
        var items = await checklist.BuildAsync(Url(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["first", "second"], items.Select(item => item.Key));
    }

    private static IProfessionalServicesChecklistStep Step(string key, int position)
    {
        var step = new Mock<IProfessionalServicesChecklistStep>();
        step.SetupGet(s => s.Key).Returns(key);
        step.SetupGet(s => s.Position).Returns(position);
        step.SetupGet(s => s.Title).Returns(new LocalizedString(key, key));
        step.SetupGet(s => s.Hint).Returns(new LocalizedString(key, key));
        step.Setup(s => s.IsDoneAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);

        return step.Object;
    }

    private static IUrlHelper Url()
    {
        var url = new Mock<IUrlHelper>();
        url.Setup(helper => helper.RouteUrl(It.IsAny<UrlRouteContext>())).Returns((UrlRouteContext context) => $"/admin/{context.RouteName}");
        url.Setup(helper => helper.Action(It.IsAny<UrlActionContext>())).Returns((UrlActionContext context) => $"/admin/{context.Action}");

        return url.Object;
    }
}
