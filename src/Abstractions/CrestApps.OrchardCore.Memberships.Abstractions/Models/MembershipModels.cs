using CrestApps.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Memberships.Models;

/// <summary>
/// Makes a product a membership: buying it puts the buyer, and the people it covers, in its roles for its length, so
/// content and features gated by those roles open to them. It can also cover a number of visits, used up one at a time
/// at check-in, such as a 10-visit pack or a drop-in pass.
/// </summary>
public sealed class MembershipPart : ContentPart
{
    /// <summary>
    /// Gets or sets the roles a member is in.
    /// </summary>
    public string[] RoleNames { get; set; } = [];

    /// <summary>
    /// Gets or sets how many days one unit lasts, or zero for a membership that doesn't end. Buying more units, or
    /// buying again while a member, adds their days.
    /// </summary>
    public int DurationDays { get; set; } = 365;

    /// <summary>
    /// Gets or sets how many people one membership covers, the buyer included: 1 for one person, more for a family or
    /// household membership.
    /// </summary>
    public int MaxPeople { get; set; } = 1;

    /// <summary>
    /// Gets or sets how many visits one unit covers, or zero for as many as the member likes. A drop-in pass is one
    /// visit. Buying more units, or buying again while a member, adds their visits.
    /// </summary>
    public int Visits { get; set; }

    /// <summary>
    /// Gets or sets how many days before a membership ends its buyer is reminded to renew it, or zero for no reminder.
    /// </summary>
    public int ReminderDays { get; set; } = 14;
}

/// <summary>
/// A member: the roles a paid order put them in, from when and until when.
/// </summary>
public sealed class Membership : CatalogItem
{
    public string UserId { get; set; }

    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the membership product.
    /// </summary>
    public string ContentItemId { get; set; }

    public string Title { get; set; }

    public string[] RoleNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the roles it put its member in, for memberships made before role grants were recorded by source
    /// (<see cref="Users.IRoleGrantService"/>). New memberships leave it empty; the role grants record what each one
    /// put its member in.
    /// </summary>
    public List<string> AddedRoleNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the orders that bought or extended it, newest last.
    /// </summary>
    public List<string> OrderIds { get; set; } = [];

    public DateTime StartsUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ends, or <see langword="null"/> for one that doesn't.
    /// </summary>
    public DateTime? EndsUtc { get; set; }

    public MembershipStatus Status { get; set; }

    public DateTime CreatedUtc { get; set; }

    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets why it ended early, such as the order being refunded.
    /// </summary>
    public string EndedReason { get; set; }

    /// <summary>
    /// Gets or sets the number on the buyer's member card, scanned or typed at check-in. A membership made before
    /// cards gets one the first time its card is shown.
    /// </summary>
    public string CardNumber { get; set; }

    /// <summary>
    /// Gets or sets how many people it covers, the buyer included.
    /// </summary>
    public int MaxPeople { get; set; } = 1;

    /// <summary>
    /// Gets or sets the people it covers besides its buyer, each with their own card.
    /// </summary>
    public List<MembershipMember> Members { get; set; } = [];

    /// <summary>
    /// Gets or sets how many visits are left, or <see langword="null"/> for a membership whose visits aren't counted.
    /// </summary>
    public int? VisitsLeft { get; set; }

    /// <summary>
    /// Gets or sets how many days before it ends its buyer is reminded to renew it, or zero for no reminder.
    /// </summary>
    public int ReminderDays { get; set; }

    /// <summary>
    /// Gets or sets when its buyer was reminded to renew it, for the end date it has now. Extending it clears it.
    /// </summary>
    public DateTime? ReminderSentUtc { get; set; }

    /// <summary>
    /// Gets or sets when one of its people last checked in.
    /// </summary>
    public DateTime? LastVisitUtc { get; set; }
}

/// <summary>
/// A person a membership covers besides its buyer, such as a family member: a name, their own card, and optionally the
/// record they are (a user, whom the membership puts in its roles too, a contact or a customer).
/// </summary>
public sealed class MembershipMember
{
    /// <summary>
    /// Gets or sets the member's id within the membership.
    /// </summary>
    public string MemberId { get; set; }

    /// <summary>
    /// Gets or sets the name shown at check-in.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the record the member is, or an empty reference for a person known only by name.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the number on the member's card.
    /// </summary>
    public string CardNumber { get; set; }

    public DateTime AddedUtc { get; set; }
}

/// <summary>
/// One check-in: who came in on which membership, when, and who let them in.
/// </summary>
public sealed class MembershipVisit : CatalogItem
{
    public string MembershipId { get; set; }

    /// <summary>
    /// Gets or sets the card that was scanned or typed.
    /// </summary>
    public string CardNumber { get; set; }

    /// <summary>
    /// Gets or sets the member who came in, or <see langword="null"/> for the membership's buyer.
    /// </summary>
    public string MemberId { get; set; }

    /// <summary>
    /// Gets or sets the person's name when they came in.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the membership's product title when they came in.
    /// </summary>
    public string Title { get; set; }

    public DateTime CheckedInUtc { get; set; }

    /// <summary>
    /// Gets or sets the user name of whoever checked them in.
    /// </summary>
    public string CheckedInBy { get; set; }

    /// <summary>
    /// Gets or sets the visits left after this one, or <see langword="null"/> when visits aren't counted.
    /// </summary>
    public int? VisitsLeft { get; set; }
}

/// <summary>
/// The outcome of a check-in.
/// </summary>
public enum MembershipCheckInStatus
{
    /// <summary>
    /// The person came in, and a visit was recorded.
    /// </summary>
    CheckedIn = 0,

    /// <summary>
    /// The person already came in today; nothing more was recorded or used.
    /// </summary>
    AlreadyCheckedIn = 1,

    /// <summary>
    /// No membership has the card.
    /// </summary>
    UnknownCard = 2,

    /// <summary>
    /// The membership ended.
    /// </summary>
    Ended = 3,

    /// <summary>
    /// The membership has no visits left.
    /// </summary>
    NoVisitsLeft = 4,
}

/// <summary>
/// What a check-in found: the membership and person the card belongs to, and the visit it recorded.
/// </summary>
public sealed class MembershipCheckInResult
{
    public MembershipCheckInStatus Status { get; init; }

    public Membership Membership { get; init; }

    /// <summary>
    /// Gets the person's name: the buyer's user name or the member's name.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets the visit recorded now, or for <see cref="MembershipCheckInStatus.AlreadyCheckedIn"/>, the earlier one.
    /// </summary>
    public MembershipVisit Visit { get; init; }
}

public enum MembershipStatus
{
    Active = 0,

    /// <summary>
    /// It ran out.
    /// </summary>
    Expired = 1,

    /// <summary>
    /// It was ended early: its order was refunded or canceled, or the store ended it.
    /// </summary>
    Revoked = 2,
}
