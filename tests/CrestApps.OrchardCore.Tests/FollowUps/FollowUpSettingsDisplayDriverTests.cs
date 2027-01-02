using System.Security.Claims;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Drivers;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.FollowUps.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;
using LocalizerFactory = CrestApps.OrchardCore.Tests.Modules.Reports.Designer.PassThroughStringLocalizerFactory;
using PassThroughLocalizer = CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<CrestApps.OrchardCore.FollowUps.Drivers.FollowUpSettingsDisplayDriver>;
using RetentionLocalizer = CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<CrestApps.OrchardCore.FollowUps.Drivers.FollowUpRetentionSettingsDisplayDriver>;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// The settings cards: what they refuse, and what the card of a kind of follow-up warns about.
/// </summary>
public sealed class FollowUpSettingsDisplayDriverTests
{
    private const string Kind = "ProposalFollowUp";

    private readonly FollowUpKind _kind = new()
    {
        Name = Kind,
        HandlerType = typeof(IFollowUpKindHandler),
        DefaultOffsets = [TimeSpan.FromDays(2)],
    };

    [Theory]
    [InlineData("2147483647")]
    [InlineData("2, 2147483647h")]
    public async Task UpdateAsync_RefusesAScheduleWithATooLargeNumber(string schedule)
    {
        // Arrange
        var context = PostedFormUpdateModel.CreateContext(new FollowUpKindSettingsViewModel { Enabled = true, Schedule = schedule });

        // Act
        await CreateDriver().UpdateAsync(Mock.Of<ISite>(), new FollowUpSettings(), context);

        // Assert
        var error = Assert.Single(context.Updater.ModelState, entry => entry.Value.Errors.Count > 0);
        Assert.EndsWith($"{Kind}.{nameof(FollowUpKindSettingsViewModel.Schedule)}", error.Key, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "days after the start")]
    [InlineData(true, "days before the date")]
    public async Task UpdateAsync_SaysWhichWayTheScheduleCounts(bool beforeAnchor, string expected)
    {
        // Arrange
        _kind.BeforeAnchor = beforeAnchor;
        var context = PostedFormUpdateModel.CreateContext(new FollowUpKindSettingsViewModel { Enabled = true, Schedule = "-7" });

        // Act
        await CreateDriver().UpdateAsync(Mock.Of<ISite>(), new FollowUpSettings(), context);

        // Assert
        var error = Assert.Single(Assert.Single(context.Updater.ModelState, entry => entry.Value.Errors.Count > 0).Value.Errors);
        Assert.Contains(expected, error.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(beforeAnchor, (await EditAsync(CreateDriver(), new FollowUpSettings())).BeforeAnchor);
    }

    [Theory]
    [InlineData(false, "office", true)]
    [InlineData(false, null, false)]
    [InlineData(true, "office", false)]
    public async Task Edit_WarnsAboutSavedBusinessHours_WhileTheFeatureIsOff(bool businessHoursEnabled, string hoursScheduleId, bool warns)
    {
        // Arrange
        var settings = new FollowUpSettings();
        settings.Kinds[Kind] = new FollowUpKindSettings { Enabled = true, Offsets = [TimeSpan.FromDays(2)], SendWindow = new FollowUpSendWindow { HoursScheduleId = hoursScheduleId } };

        // Act
        var model = await EditAsync(CreateDriver(businessHoursEnabled), settings);

        // Assert
        Assert.Equal(warns, model.BusinessHoursIgnored);
        Assert.False(model.NothingSends);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public async Task Edit_WarnsThatNothingSendsAKindWithoutAHandler(bool enabled, bool observerSends, bool warns)
    {
        // Arrange
        _kind.HandlerType = null;
        var settings = new FollowUpSettings();
        settings.Kinds[Kind] = new FollowUpKindSettings { Enabled = enabled, Offsets = [TimeSpan.FromDays(2)] };
        var observer = new Mock<IFollowUpObserver>();
        observer.Setup(value => value.SendsStepsOf(_kind)).Returns(observerSends);

        // Act
        var model = await EditAsync(CreateDriver(observers: [observer.Object]), settings);

        // Assert
        Assert.Equal(warns, model.NothingSends);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(FollowUpSettings.MaxRetentionDays)]
    public async Task UpdateAsync_SavesHowLongEndedFollowUpsAreKept(int days)
    {
        // Arrange
        var settings = new FollowUpSettings();
        var context = PostedFormUpdateModel.CreateContext(new FollowUpRetentionSettingsViewModel { RetentionDays = days });

        // Act
        await CreateRetentionDriver().UpdateAsync(Mock.Of<ISite>(), settings, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(days, settings.RetentionDays);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(FollowUpSettings.MaxRetentionDays + 1)]
    public async Task UpdateAsync_RefusesHowLongEndedFollowUpsAreKept_OutsideItsLimits(int? days)
    {
        // Arrange
        var settings = new FollowUpSettings();
        var context = PostedFormUpdateModel.CreateContext(new FollowUpRetentionSettingsViewModel { RetentionDays = days });

        // Act
        await CreateRetentionDriver().UpdateAsync(Mock.Of<ISite>(), settings, context);

        // Assert
        var error = Assert.Single(context.Updater.ModelState, entry => entry.Value.Errors.Count > 0);
        Assert.EndsWith(nameof(FollowUpRetentionSettingsViewModel.RetentionDays), error.Key, StringComparison.Ordinal);
        Assert.Equal(365, settings.RetentionDays);
    }

    private static async Task<FollowUpKindSettingsViewModel> EditAsync(FollowUpSettingsDisplayDriver driver, FollowUpSettings settings)
        => Assert.Single(await DisplayResultModels.BuildAsync<FollowUpKindSettingsViewModel>(driver.Edit(Mock.Of<ISite>(), settings, null)));

    private static FollowUpRetentionSettingsDisplayDriver CreateRetentionDriver()
        => new(CreateHttpContextAccessor(), CreateAuthorizationService(), new RetentionLocalizer());

    private static HttpContextAccessor CreateHttpContextAccessor()
        => new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("Test")) } };

    private static IAuthorizationService CreateAuthorizationService()
    {
        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return authorizationService.Object;
    }

    private FollowUpSettingsDisplayDriver CreateDriver(bool businessHoursEnabled = false, IEnumerable<IFollowUpObserver> observers = null)
    {
        var catalog = new Mock<IFollowUpKindCatalog>();
        catalog.Setup(kinds => kinds.List()).Returns([_kind]);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(new DateTime(2026, 1, 15, 18, 0, 0, DateTimeKind.Utc));

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(Mock.Of<ISite>(site => site.TimeZoneId == "America/Los_Angeles"));

        return new FollowUpSettingsDisplayDriver(
            catalog.Object,
            CreateHttpContextAccessor(),
            CreateAuthorizationService(),
            new FollowUpSendWindowService(siteService.Object, clock.Object, []),
            new FollowUpSenders(observers ?? []),
            clock.Object,
            new LocalizerFactory(),
            Options.Create(new FollowUpsUiOptions { BusinessHoursEnabled = businessHoursEnabled }),
            new PassThroughLocalizer());
    }
}
