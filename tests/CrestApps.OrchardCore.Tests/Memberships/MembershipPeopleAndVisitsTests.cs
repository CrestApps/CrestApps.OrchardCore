using CrestApps.OrchardCore.Memberships;
using CrestApps.OrchardCore.Memberships.Indexes;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Users;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using MembershipService = CrestApps.OrchardCore.Memberships.Services.MembershipService;

namespace CrestApps.OrchardCore.Tests.Memberships;

/// <summary>
/// A membership covers its buyer and the people they add, each with their own card; visit packs and drop-ins count
/// visits used at check-in, once a day; and the buyer is reminded to renew once for each end date.
/// </summary>
public sealed class MembershipPeopleAndVisitsTests
{
    private const string BuyerId = "buyer";

    // Noon in a site 5 hours behind UTC: its day started at 05:00 UTC.
    private static readonly DateTime _now = new(2026, 12, 12, 17, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryMembershipStore _store = new();
    private readonly InMemoryMembershipVisitStore _visits = new();
    private readonly Mock<IRoleGrantService> _grants = new();
    private readonly Mock<IMembershipObserver> _observer = new();
    private DateTime _utcNow = _now;

    [Fact]
    public async Task Buying_AFamilyPack_GivesTheBuyerACard_AndCountsItsVisitsForEveryUnit()
    {
        var membership = await BuyAsync(new MembershipPart { RoleNames = ["Member"], DurationDays = 365, MaxPeople = 4, Visits = 10, ReminderDays = 30 }, quantity: 2);

        Assert.Equal(4, membership.MaxPeople);
        Assert.Equal(20, membership.VisitsLeft);
        Assert.Equal(30, membership.ReminderDays);
        Assert.NotNull(MembershipCards.Normalize(membership.CardNumber));
        _grants.Verify(grants => grants.GrantAsync(BuyerId, "Member", MembershipsConstants.RoleGrantSourceName, membership.ItemId), Times.Once);
    }

    [Fact]
    public async Task Buying_AVisitPackWithNoRoles_StillMakesAMembership()
    {
        var membership = await BuyAsync(new MembershipPart { RoleNames = [], DurationDays = 90, Visits = 10 });

        Assert.Equal(10, membership.VisitsLeft);
        _grants.Verify(grants => grants.GrantAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task BuyingAgain_AddsVisits_KeepsTheCard_AndRemindsAgainForTheNewEndDate()
    {
        var part = new MembershipPart { RoleNames = ["Member"], DurationDays = 30, Visits = 10, ReminderDays = 7 };
        var membership = await BuyAsync(part);
        var card = membership.CardNumber;
        membership.VisitsLeft = 3;
        membership.ReminderSentUtc = _now;

        await BuyAsync(part, orderId: "order-2");

        Assert.Equal(13, membership.VisitsLeft);
        Assert.Equal(card, membership.CardNumber);
        Assert.Null(membership.ReminderSentUtc);
        Assert.Equal(_now.AddDays(60), membership.EndsUtc);
    }

    [Fact]
    public async Task AddMember_UpToTheMembershipsPeople_GivesEachACard_AndPutsAUserInTheRoles()
    {
        var membership = await BuyAsync(new MembershipPart { RoleNames = ["Member"], MaxPeople = 3 });
        var service = Service();

        var child = await service.AddMemberAsync(membership, "Sam", default, TestContext.Current.CancellationToken);
        var partner = await service.AddMemberAsync(membership, "Alex", new PartyRef(PartyKinds.User, "partner"), TestContext.Current.CancellationToken);
        var fourth = await service.AddMemberAsync(membership, "One too many", default, TestContext.Current.CancellationToken);

        Assert.NotNull(child);
        Assert.NotNull(partner);
        Assert.Null(fourth);
        Assert.Equal(2, membership.Members.Count);
        Assert.Equal(3, new[] { membership.CardNumber, child.CardNumber, partner.CardNumber }.Distinct().Count());
        _grants.Verify(grants => grants.GrantAsync("partner", "Member", MembershipsConstants.RoleGrantSourceName, membership.ItemId), Times.Once);
    }

    [Fact]
    public async Task AddMember_RefusesTheBuyer_AndARecordAlreadyOnTheMembership()
    {
        var membership = await BuyAsync(new MembershipPart { RoleNames = ["Member"], MaxPeople = 4 });
        var service = Service();
        var partner = new PartyRef(PartyKinds.User, "partner");

        Assert.Null(await service.AddMemberAsync(membership, "Me again", new PartyRef(PartyKinds.User, BuyerId), TestContext.Current.CancellationToken));
        Assert.NotNull(await service.AddMemberAsync(membership, "Alex", partner, TestContext.Current.CancellationToken));
        Assert.Null(await service.AddMemberAsync(membership, "Alex again", partner, TestContext.Current.CancellationToken));
        Assert.NotNull(await service.AddMemberAsync(membership, "Sam", default, TestContext.Current.CancellationToken));
        Assert.NotNull(await service.AddMemberAsync(membership, "Sam", default, TestContext.Current.CancellationToken));

        Assert.True(MembershipService.Covers(membership, partner));
        Assert.False(MembershipService.Covers(membership, default));
        Assert.Equal(3, membership.Members.Count);
    }

    [Fact]
    public async Task RemoveMember_TakesAUserOutOfTheRoles_ButNeverTheBuyer()
    {
        var membership = await BuyAsync(new MembershipPart { RoleNames = ["Member"], MaxPeople = 3 });
        var service = Service();
        var partner = await service.AddMemberAsync(membership, "Alex", new PartyRef(PartyKinds.User, "partner"), TestContext.Current.CancellationToken);

        // Imported data may list the buyer as one of their people; removing that entry keeps the buyer's roles.
        var self = new MembershipMember { MemberId = "self", Name = "Me again", Party = new PartyRef(PartyKinds.User, BuyerId), CardNumber = MembershipCards.Generate() };
        membership.Members.Add(self);

        Assert.True(await service.RemoveMemberAsync(membership, partner.MemberId, TestContext.Current.CancellationToken));
        Assert.True(await service.RemoveMemberAsync(membership, self.MemberId, TestContext.Current.CancellationToken));

        _grants.Verify(grants => grants.RevokeAsync("partner", "Member", MembershipsConstants.RoleGrantSourceName, membership.ItemId), Times.Once);
        _grants.Verify(grants => grants.RevokeAsync(BuyerId, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        Assert.Empty(membership.Members);
    }

    [Fact]
    public async Task Ending_AMembership_TakesEveryUserItCoversOutOfTheRoles()
    {
        var membership = await BuyAsync(new MembershipPart { RoleNames = ["Member"], MaxPeople = 2 });
        var service = Service();
        await service.AddMemberAsync(membership, "Alex", new PartyRef(PartyKinds.User, "partner"), TestContext.Current.CancellationToken);

        await service.EndAsync(membership, MembershipStatus.Revoked, "Refunded.", TestContext.Current.CancellationToken);

        _grants.Verify(grants => grants.RevokeAsync(BuyerId, "Member", MembershipsConstants.RoleGrantSourceName, membership.ItemId), Times.Once);
        _grants.Verify(grants => grants.RevokeAsync("partner", "Member", MembershipsConstants.RoleGrantSourceName, membership.ItemId), Times.Once);
    }

    [Fact]
    public async Task CheckIn_UsesOneVisit_AndRecordsWhoCameIn()
    {
        var membership = await BuyAsync(new MembershipPart { DurationDays = 30, Visits = 10, MaxPeople = 2 });
        var child = await Service().AddMemberAsync(membership, "Sam", default, TestContext.Current.CancellationToken);

        // Typed in lower case with a space, as read out from the card.
        var result = await CheckIn().CheckInAsync(MembershipCards.Format(child.CardNumber).ToLowerInvariant(), "frontdesk", TestContext.Current.CancellationToken);

        Assert.Equal(MembershipCheckInStatus.CheckedIn, result.Status);
        Assert.Equal("Sam", result.Name);
        Assert.Equal(9, membership.VisitsLeft);
        var visit = Assert.Single(_visits.Entries);
        Assert.Equal((membership.ItemId, child.MemberId, "frontdesk", 9), (visit.MembershipId, visit.MemberId, visit.CheckedInBy, visit.VisitsLeft));
        _observer.Verify(observer => observer.CheckedInAsync(membership, visit, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CheckIn_TwiceTheSameDay_UsesOneVisit_ButTheNextDayUsesAnother()
    {
        var membership = await BuyAsync(new MembershipPart { DurationDays = 30, Visits = 10 });
        var checkIn = CheckIn();

        await checkIn.CheckInAsync(membership.CardNumber, "frontdesk", TestContext.Current.CancellationToken);
        _utcNow = _now.AddHours(3);
        var again = await checkIn.CheckInAsync(membership.CardNumber, "frontdesk", TestContext.Current.CancellationToken);

        Assert.Equal(MembershipCheckInStatus.AlreadyCheckedIn, again.Status);
        Assert.Equal(9, membership.VisitsLeft);

        // 07:00 UTC the next day is 02:00 there: a new day.
        _utcNow = new DateTime(2026, 12, 13, 7, 0, 0, DateTimeKind.Utc);
        var tomorrow = await checkIn.CheckInAsync(membership.CardNumber, "frontdesk", TestContext.Current.CancellationToken);

        Assert.Equal(MembershipCheckInStatus.CheckedIn, tomorrow.Status);
        Assert.Equal(8, membership.VisitsLeft);
        Assert.Equal(2, _visits.Entries.Count);
    }

    [Fact]
    public async Task CheckIn_RefusesADropInWithNoVisitsLeft_AnEndedMembership_AndAnUnknownCard()
    {
        var dropIn = await BuyAsync(new MembershipPart { DurationDays = 30, Visits = 1 });
        dropIn.VisitsLeft = 0;
        var ended = await BuyAsync(new MembershipPart { DurationDays = 30, Visits = 0 }, contentItemId: "gold", orderId: "order-2");
        ended.Status = MembershipStatus.Expired;
        var checkIn = CheckIn();

        Assert.Equal(MembershipCheckInStatus.NoVisitsLeft, (await checkIn.CheckInAsync(dropIn.CardNumber, "frontdesk", TestContext.Current.CancellationToken)).Status);
        Assert.Equal(MembershipCheckInStatus.Ended, (await checkIn.CheckInAsync(ended.CardNumber, "frontdesk", TestContext.Current.CancellationToken)).Status);
        Assert.Equal(MembershipCheckInStatus.UnknownCard, (await checkIn.CheckInAsync("AAAAA BBBBB", "frontdesk", TestContext.Current.CancellationToken)).Status);
        Assert.Equal(MembershipCheckInStatus.UnknownCard, (await checkIn.CheckInAsync("not a card", "frontdesk", TestContext.Current.CancellationToken)).Status);
        Assert.Empty(_visits.Entries);
    }

    [Fact]
    public async Task CheckIn_AfterTheEndDate_IsRefusedBeforeTheHourlyTaskEndsIt()
    {
        var membership = await BuyAsync(new MembershipPart { DurationDays = 1 });
        _utcNow = _now.AddDays(2);

        var result = await CheckIn().CheckInAsync(membership.CardNumber, "frontdesk", TestContext.Current.CancellationToken);

        Assert.Equal(MembershipCheckInStatus.Ended, result.Status);
    }

    [Fact]
    public async Task Remind_TellsTheObserversOnceForEachEndDate()
    {
        var membership = await BuyAsync(new MembershipPart { RoleNames = ["Member"], DurationDays = 30, ReminderDays = 7 });
        var service = Service();

        Assert.Equal(0, await service.RemindAsync(10, TestContext.Current.CancellationToken));

        _utcNow = _now.AddDays(24);
        Assert.Equal(1, await service.RemindAsync(10, TestContext.Current.CancellationToken));
        Assert.Equal(0, await service.RemindAsync(10, TestContext.Current.CancellationToken));

        Assert.Equal(_utcNow, membership.ReminderSentUtc);
        _observer.Verify(observer => observer.RenewalDueAsync(membership, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(MembershipStatus.Active, 30, 7, true)]
    [InlineData(MembershipStatus.Active, 30, 0, false)]
    [InlineData(MembershipStatus.Active, 0, 7, false)]
    [InlineData(MembershipStatus.Active, 5, 7, false)]
    [InlineData(MembershipStatus.Expired, 30, 7, false)]
    public void RemindAfter_IsTheReminderDaysBeforeTheEnd_OfAnActiveMembershipThatLastsLonger(MembershipStatus status, int days, int reminderDays, bool due)
    {
        var membership = new Membership { Status = status, StartsUtc = _now, EndsUtc = days == 0 ? null : _now.AddDays(days), ReminderDays = reminderDays };

        var remindAfter = MembershipIndexProvider.GetRemindAfterUtc(membership);

        Assert.Equal(due ? _now.AddDays(days - reminderDays) : null, remindAfter);
    }

    [Theory]
    [InlineData("abcde fghj2", "ABCDEFGHJ2")]
    [InlineData("ABCDE-FGHJ2", "ABCDEFGHJ2")]
    [InlineData("ABCDEFGHJ", null)]
    [InlineData("ABCDEFGHI2", null)]
    [InlineData("", null)]
    public void CardNumbers_AreReadWhateverTheCaseSpacesOrDashes(string typed, string expected)
        => Assert.Equal(expected, MembershipCards.Normalize(typed));

    /// <summary>
    /// A recipe can store a membership with roles no purchase may grant; a person added to it must not get them.
    /// </summary>
    [Fact]
    public async Task AddMember_GivesOnlyTheRolesAPurchaseMayGrant()
    {
        // Arrange
        var membership = await BuyAsync(new MembershipPart { RoleNames = ["Member"], MaxPeople = 3 });
        membership.RoleNames = ["Member", "Administrator"];

        // Act
        var member = await Service().AddMemberAsync(membership, "Ben", new PartyRef(PartyKinds.User, "user-2"), TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(member);
        _grants.Verify(grants => grants.GrantAsync("user-2", "Member", It.IsAny<string>(), membership.ItemId), Times.Once);
        _grants.Verify(grants => grants.GrantAsync(It.IsAny<string>(), "Administrator", It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    private async Task<Membership> BuyAsync(MembershipPart part, int quantity = 1, string contentItemId = "family", string orderId = "order-1")
    {
        var line = new OrderLine { LineId = "line-" + orderId, ContentItemId = contentItemId, Title = "Family membership", Quantity = quantity };
        var order = new Order { ItemId = orderId, UserId = BuyerId, Lines = [line] };

        Assert.True(await Service().GrantLineAsync(order, line, part, TestContext.Current.CancellationToken));

        return _store.Entries.Single(entry => entry.ContentItemId == contentItemId && entry.Status == MembershipStatus.Active);
    }

    private MembershipService Service()
    {
        var users = new Mock<IUserService>();
        users.Setup(service => service.GetUserByUniqueIdAsync(BuyerId)).ReturnsAsync(new User { UserId = BuyerId, UserName = "ann" });

        _grants.Setup(grants => grants.GrantAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        _grants.Setup(grants => grants.RevokeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);

        return new MembershipService(_store, users.Object, _grants.Object, MembershipDoubles.RoleGrantPolicy(), SiteServiceFactory.Create(new MembershipSettings()), Clock(), [_observer.Object]);
    }

    private MembershipCheckInService CheckIn()
    {
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(clock => clock.GetLocalNowAsync()).ReturnsAsync(() => new DateTimeOffset(_utcNow).ToOffset(TimeSpan.FromHours(-5)));
        localClock.Setup(clock => clock.ConvertToUtcAsync(It.IsAny<DateTime>())).ReturnsAsync((DateTime local) => DateTime.SpecifyKind(local.AddHours(5), DateTimeKind.Utc));

        return new MembershipCheckInService(_store, _visits, Clock(), localClock.Object, [_observer.Object]);
    }

    private IClock Clock()
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(() => _utcNow);

        return clock.Object;
    }
}
