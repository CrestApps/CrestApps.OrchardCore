using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Controls;
using CrestApps.OrchardCore.Surveys.Core.Controls.Date;
using CrestApps.OrchardCore.Surveys.Core.ViewModels;
using CrestApps.OrchardCore.Surveys.Drivers.Controls;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;

namespace CrestApps.OrchardCore.Tests.Surveys.Controls;

/// <summary>
/// The designer's settings editor of Date questions.
/// </summary>
public sealed class DateSettingsDisplayDriverTests
{
    [Fact]
    public async Task UpdateAsync_FromATimeToADate_ClearsTheLimitsEnteredAsTimes()
    {
        // Arrange: the limits were shown as time inputs, so the browser posts times, which bind to today's date.
        var question = Question(new DateSettings { Mode = DateMode.Time, Min = new DateTime(2000, 1, 1, 9, 0, 0), Max = new DateTime(2000, 1, 1, 17, 0, 0) });
        var today = DateTime.Today;

        // Act
        await Post(question, new DateSettings { Mode = DateMode.Date, Min = today.AddHours(9), Max = today.AddHours(17) });

        // Assert
        var settings = question.GetSettings<DateSettings>();
        Assert.Equal(DateMode.Date, settings.Mode);
        Assert.Null(settings.Min);
        Assert.Null(settings.Max);
    }

    [Fact]
    public async Task UpdateAsync_FromADateToATime_ClearsTheLimitsEnteredAsDates()
    {
        // Arrange: the limits were shown as date inputs, so the browser posts dates at midnight.
        var question = Question(new DateSettings { Mode = DateMode.Date, Min = new DateTime(2026, 1, 1), Max = new DateTime(2026, 12, 31) });

        // Act
        await Post(question, new DateSettings { Mode = DateMode.Time, Min = new DateTime(2026, 1, 1), Max = new DateTime(2026, 12, 31) });

        // Assert
        var settings = question.GetSettings<DateSettings>();
        Assert.Equal(DateMode.Time, settings.Mode);
        Assert.Null(settings.Min);
        Assert.Null(settings.Max);
    }

    [Theory]
    [InlineData(DateMode.Date, "2026-03-01T00:00:00", "2026-03-31T00:00:00")]
    [InlineData(DateMode.Time, "2000-01-01T09:30:00", "2000-01-01T17:45:00")]
    public async Task UpdateAsync_FromADateAndTime_KeepsThePartTheNewModeAsksFor(DateMode mode, string expectedMin, string expectedMax)
    {
        // Arrange: a date and a time carries both parts, so either one can be kept.
        var question = Question(new DateSettings { Mode = DateMode.DateTime, Min = new DateTime(2026, 3, 1, 9, 30, 0), Max = new DateTime(2026, 3, 31, 17, 45, 0) });

        // Act
        await Post(question, new DateSettings { Mode = mode, Min = new DateTime(2026, 3, 1, 9, 30, 0), Max = new DateTime(2026, 3, 31, 17, 45, 0) });

        // Assert
        var settings = question.GetSettings<DateSettings>();
        Assert.Equal(DateTime.Parse(expectedMin, System.Globalization.CultureInfo.InvariantCulture), settings.Min);
        Assert.Equal(DateTime.Parse(expectedMax, System.Globalization.CultureInfo.InvariantCulture), settings.Max);
    }

    [Fact]
    public async Task UpdateAsync_WithTheSameMode_KeepsTheLimits()
    {
        // Arrange
        var question = Question(new DateSettings { Mode = DateMode.Time, Min = new DateTime(2000, 1, 1, 9, 0, 0) });
        var today = DateTime.Today;

        // Act
        await Post(question, new DateSettings { Mode = DateMode.Time, Min = today.AddHours(8), Max = today.AddHours(18) });

        // Assert
        var settings = question.GetSettings<DateSettings>();
        Assert.Equal(new DateTime(2000, 1, 1, 8, 0, 0), settings.Min);
        Assert.Equal(new DateTime(2000, 1, 1, 18, 0, 0), settings.Max);
    }

    private static SurveyQuestion Question(DateSettings settings)
    {
        var question = new SurveyQuestion { Id = "q1", ControlType = SurveyControlNames.Date };
        question.SetSettings(settings);

        return question;
    }

    private static async Task Post(SurveyQuestion question, DateSettings posted)
        => await new DateSettingsDisplayDriver(new PassThroughStringLocalizer<DateSettingsDisplayDriver>())
            .UpdateAsync(question, PostedFormUpdateModel.CreateContext(new SurveyControlSettingsViewModel<DateSettings> { Settings = posted }));
}
