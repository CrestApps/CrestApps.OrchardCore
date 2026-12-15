using System.Security.Claims;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Pins what the Manage Calendars page moved into <see cref="CalendarCreation"/>: a calendar whose type belongs to a user
/// starts as the creator's, and the creator of a calendar they do not own gets one Manage share on it.
/// </summary>
public sealed class CalendarCreationTests
{
    /// <summary>
    /// A new calendar of a type that belongs to a user is owned by the creator and named after them.
    /// </summary>
    [Fact]
    public async Task NewAsync_UserCalendar_IsTheCreatorsAndNamedAfterThem()
    {
        // Arrange
        var service = ServiceReturning(new Calendar { Type = "personal", OwnerKind = CalendarOwnerKind.User });

        // Act
        var calendar = await CalendarCreation.NewAsync(service.Object, "personal", User("ada", "Ada"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("ada", calendar.OwnerId);
        Assert.Equal("Ada", calendar.Name);
        service.Verify(calendars => calendars.NewAsync("personal", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A new calendar of a type that does not belong to a user keeps the owner and name the type gave it.
    /// </summary>
    [Fact]
    public async Task NewAsync_OtherCalendar_KeepsItsOwnerAndName()
    {
        // Arrange
        var service = ServiceReturning(new Calendar { Type = "room", OwnerKind = CalendarOwnerKind.Resource, OwnerId = "room-1", Name = "Room 1" });

        // Act
        var calendar = await CalendarCreation.NewAsync(service.Object, "room", User("ada", "Ada"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("room-1", calendar.OwnerId);
        Assert.Equal("Room 1", calendar.Name);
    }

    /// <summary>
    /// An unknown type gives no calendar, so the page answers Not Found.
    /// </summary>
    [Fact]
    public async Task NewAsync_UnknownType_GivesNoCalendar()
    {
        // Arrange
        var service = ServiceReturning(null);

        // Act
        var calendar = await CalendarCreation.NewAsync(service.Object, "unknown", User("ada", "Ada"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(calendar);
    }

    /// <summary>
    /// The creator of a calendar they do not own gets a Manage share, under their name.
    /// </summary>
    [Fact]
    public void EnsureCreatorCanManage_CalendarOfSomeoneElse_AddsAManageShare()
    {
        // Arrange
        var calendar = new Calendar { OwnerKind = CalendarOwnerKind.Resource, OwnerId = "room-1" };

        // Act
        CalendarCreation.EnsureCreatorCanManage(calendar, User("ada", "Ada"));

        // Assert
        var share = Assert.Single(calendar.Shares);
        Assert.Equal(CalendarPrincipalKind.User, share.PrincipalKind);
        Assert.Equal("ada", share.PrincipalId);
        Assert.Equal("Ada", share.DisplayName);
        Assert.Equal(CalendarAccessLevel.Manage, share.Access);
    }

    /// <summary>
    /// A creator who already has a Manage share gets no second one, while a lesser share of theirs does not count.
    /// </summary>
    [Fact]
    public void EnsureCreatorCanManage_ExistingManageShare_IsNotRepeated()
    {
        // Arrange
        var managed = new Calendar { OwnerKind = CalendarOwnerKind.Role, OwnerId = "SALES" };
        managed.Shares.Add(new CalendarShare { PrincipalKind = CalendarPrincipalKind.User, PrincipalId = "ada", Access = CalendarAccessLevel.Manage });
        var viewed = new Calendar { OwnerKind = CalendarOwnerKind.Role, OwnerId = "SALES" };
        viewed.Shares.Add(new CalendarShare { PrincipalKind = CalendarPrincipalKind.User, PrincipalId = "ada", Access = CalendarAccessLevel.Read });

        // Act
        CalendarCreation.EnsureCreatorCanManage(managed, User("ada", "Ada"));
        CalendarCreation.EnsureCreatorCanManage(viewed, User("ada", "Ada"));

        // Assert
        Assert.Single(managed.Shares);
        Assert.Equal(2, viewed.Shares.Count);
        Assert.Contains(viewed.Shares, share => share.PrincipalId == "ada" && share.Access == CalendarAccessLevel.Manage);
    }

    /// <summary>
    /// The owner of a user calendar, and a request without a signed-in user, get no share.
    /// </summary>
    [Fact]
    public void EnsureCreatorCanManage_OwnCalendarOrNoUser_AddsNoShare()
    {
        // Arrange
        var own = new Calendar { OwnerKind = CalendarOwnerKind.User, OwnerId = "ada" };
        var anonymous = new Calendar { OwnerKind = CalendarOwnerKind.Resource, OwnerId = "room-1" };

        // Act
        CalendarCreation.EnsureCreatorCanManage(own, User("ada", "Ada"));
        CalendarCreation.EnsureCreatorCanManage(anonymous, new ClaimsPrincipal(new ClaimsIdentity()));

        // Assert
        Assert.Empty(own.Shares);
        Assert.Empty(anonymous.Shares);
    }

    private static Mock<ICalendarService> ServiceReturning(Calendar calendar)
    {
        var service = new Mock<ICalendarService>();
        service
            .Setup(calendars => calendars.NewAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(calendar);

        return service;
    }

    private static ClaimsPrincipal User(string userId, string userName)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, userName)], "Test"));
}
