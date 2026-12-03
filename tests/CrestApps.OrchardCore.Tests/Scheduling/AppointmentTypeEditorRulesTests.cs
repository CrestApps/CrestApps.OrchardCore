using CrestApps.OrchardCore.Scheduling.Core.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Scheduling.ViewModels;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Scheduling;

/// <summary>
/// Pins the rules the appointment type editor moved into <see cref="AppointmentTypeEditorRules"/>: what it refuses and on
/// which field, the ranges it keeps the numbers in, and how it stores the resource groups, on a real SQLite store.
/// </summary>
public sealed class AppointmentTypeEditorRulesTests
{
    /// <summary>
    /// A missing name, a length or interval under 5 minutes, a resource in two groups and another type's address are
    /// refused, in that order and on their fields; the type is still changed, and the caller does not save it.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_RefusesBadInput_OnItsFields_InOrder()
    {
        // Arrange
        await using var harness = await SchedulingTestSupport.CreateAsync();
        await harness.RunAsync(services => services.GetRequiredService<AppointmentTypeStore>().CreateAsync(new AppointmentType { ItemId = "type-1", Name = "Existing", Slug = "checkup" }).AsTask());
        var type = new AppointmentType { ItemId = "type-2", Name = "Before" };
        var posted = new AppointmentTypeViewModel
        {
            Name = " ",
            Slug = " Checkup ",
            DurationMinutes = 30,
            SlotIntervalMinutes = 4,
            Requirements =
            [
                new() { ResourceIds = ["staff-1"] },
                new() { ResourceIds = ["staff-1", "room-1"] },
            ],
        };

        // Act
        var errors = await ApplyAsync(harness, type, posted);

        // Assert
        Assert.Equal(
        [
            (nameof(AppointmentTypeViewModel.Name), "The name is required."),
            (nameof(AppointmentTypeViewModel.DurationMinutes), "The length and the time between start times must be at least 5 minutes."),
            (nameof(AppointmentTypeViewModel.Requirements), "A resource can be in only one group."),
            (nameof(AppointmentTypeViewModel.Slug), "Another appointment type uses this address."),
        ], errors);
        Assert.Equal(string.Empty, type.Name);
        Assert.Equal("checkup", type.Slug);
    }

    /// <summary>
    /// The type's own address is accepted again, and a blank address is stored as none.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_OwnOrBlankAddress_IsAccepted()
    {
        // Arrange
        await using var harness = await SchedulingTestSupport.CreateAsync();
        var existing = new AppointmentType { ItemId = "type-1", Name = "Existing", Slug = "checkup" };
        await harness.RunAsync(services => services.GetRequiredService<AppointmentTypeStore>().CreateAsync(existing).AsTask());
        var blank = new AppointmentType { ItemId = "type-2", Slug = "old" };

        // Act
        var ownErrors = await ApplyAsync(harness, existing, Valid("checkup"));
        var blankErrors = await ApplyAsync(harness, blank, Valid(" "));

        // Assert
        Assert.Empty(ownErrors);
        Assert.Empty(blankErrors);
        Assert.Equal("checkup", existing.Slug);
        Assert.Null(blank.Slug);
    }

    /// <summary>
    /// Valid input is applied trimmed, the address is made from letters and digits, and the numbers are kept in range:
    /// negatives become zero, the horizon between 1 and 730 days, the capacity at least 1, the hold between 1 and 1440
    /// minutes.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_ValidInput_IsAppliedWithinRanges()
    {
        // Arrange
        await using var harness = await SchedulingTestSupport.CreateAsync();
        var type = new AppointmentType { ItemId = "type-1" };
        var posted = Valid("  Annual Checkup!! 2026 ");
        posted.Name = "  Checkup ";
        posted.Description = " Once a year ";
        posted.BufferBeforeMinutes = -5;
        posted.BufferAfterMinutes = 10;
        posted.MinimumNoticeMinutes = -1;
        posted.HorizonDays = 5000;
        posted.MaxPerDay = -2;
        posted.MaxPerWeek = 7;
        posted.MaxUpcomingPerCustomer = -3;
        posted.CancelNoticeMinutes = -4;
        posted.RescheduleNoticeMinutes = 60;
        posted.Capacity = 0;
        posted.HoldMinutes = 5000;
        posted.RequiresConfirmation = true;
        posted.AllowSelfService = true;
        posted.Location = " Clinic ";
        posted.Color = "#123456";
        posted.Enabled = true;

        // Act
        var errors = await ApplyAsync(harness, type, posted);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("Checkup", type.Name);
        Assert.Equal("Once a year", type.Description);
        Assert.Equal("annual-checkup-2026", type.Slug);
        Assert.Equal((30, 15), (type.DurationMinutes, type.SlotIntervalMinutes));
        Assert.Equal((0, 10, 0), (type.BufferBeforeMinutes, type.BufferAfterMinutes, type.MinimumNoticeMinutes));
        Assert.Equal(730, type.HorizonDays);
        Assert.Equal((0, 7, 0), (type.MaxPerDay, type.MaxPerWeek, type.MaxUpcomingPerCustomer));
        Assert.Equal((0, 60), (type.CancelNoticeMinutes, type.RescheduleNoticeMinutes));
        Assert.Equal(1, type.Capacity);
        Assert.Equal(1440, type.HoldMinutes);
        Assert.True(type.RequiresConfirmation);
        Assert.True(type.AllowSelfService);
        Assert.Equal("Clinic", type.Location);
        Assert.Equal("#123456", type.Color);
        Assert.True(type.Enabled);
    }

    /// <summary>
    /// One unnamed group without weights is stored the simple way, as the type's resources (once each) and assignment,
    /// with no requirements; an empty group is left out and an unknown assignment is any available.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_OneSimpleGroup_IsStoredAsTheTypesResources()
    {
        // Arrange
        await using var harness = await SchedulingTestSupport.CreateAsync();
        var type = new AppointmentType { ItemId = "type-1", ResourceRequirements = [new() { Name = "Old", ResourceIds = ["old"] }] };
        var posted = Valid(null);
        posted.Requirements =
        [
            new() { ResourceIds = ["staff-1", "", "staff-1", "staff-2"], Assignment = "Unknown" },
            new() { ResourceIds = ["", null] },
        ];

        // Act
        var errors = await ApplyAsync(harness, type, posted);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(["staff-1", "staff-2"], type.ResourceIds);
        Assert.Equal(AppointmentAssignment.AnyAvailable, type.Assignment);
        Assert.Empty(type.ResourceRequirements);
    }

    /// <summary>
    /// Named groups are stored as requirements with every resource in the type's resources too; only round robin keeps
    /// weights, only those above 1 and for its own resources, at most 100.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_NamedGroups_AreStoredAsRequirements()
    {
        // Arrange
        await using var harness = await SchedulingTestSupport.CreateAsync();
        var type = new AppointmentType { ItemId = "type-1" };
        var posted = Valid(null);
        posted.Requirements =
        [
            new() { Name = " Staff ", ResourceIds = ["staff-1", "staff-2"], Assignment = nameof(AppointmentAssignment.RoundRobin), Weights = new() { ["staff-1"] = 300, ["staff-2"] = 1, ["room-1"] = 5 } },
            new() { Name = "Room", ResourceIds = ["room-1"], Assignment = nameof(AppointmentAssignment.AnyAvailable), Weights = new() { ["room-1"] = 4 } },
        ];

        // Act
        var errors = await ApplyAsync(harness, type, posted);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(["Staff", "Room"], type.ResourceRequirements.Select(requirement => requirement.Name));
        Assert.Equal(["staff-1", "staff-2", "room-1"], type.ResourceIds);
        Assert.Equal(AppointmentAssignment.RoundRobin, type.Assignment);
        Assert.Equal(new Dictionary<string, int> { ["staff-1"] = 100 }, type.ResourceRequirements[0].Weights);
        Assert.Empty(type.ResourceRequirements[1].Weights);
    }

    private static AppointmentTypeViewModel Valid(string slug)
        => new()
        {
            Name = "Checkup",
            Slug = slug,
            DurationMinutes = 30,
            SlotIntervalMinutes = 15,
            HorizonDays = 60,
            Capacity = 1,
            HoldMinutes = 15,
        };

    private static Task<List<(string Key, string Message)>> ApplyAsync(CalendarTestHarness harness, AppointmentType type, AppointmentTypeViewModel posted)
        => harness.RunAsync(
            async services => (await AppointmentTypeEditorRules.ApplyAsync(type, posted, services.GetRequiredService<AppointmentTypeStore>(), RecipeRoundTrip.Localizer<AppointmentTypeEditorRulesTests>()))
                .Select(error => (error.Key, error.Value.Value))
                .ToList(),
            commit: false);
}
