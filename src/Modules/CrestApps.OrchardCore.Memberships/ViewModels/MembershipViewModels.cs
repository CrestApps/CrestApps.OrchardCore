using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Memberships.ViewModels;

public class MembershipPartViewModel
{
    public string[] RoleNames { get; set; } = [];

    public int DurationDays { get; set; }

    public int MaxPeople { get; set; } = 1;

    public int Visits { get; set; }

    public int ReminderDays { get; set; }

    [BindNever]
    public IReadOnlyList<string> AvailableRoles { get; set; } = [];

    [BindNever]
    public bool CanChangeRoles { get; set; }
}

public class MembershipsIndexViewModel
{
    public string Search { get; set; }

    public MembershipStatus? Status { get; set; }

    [BindNever]
    public AdminListContext<Membership> List { get; set; }
}

public class AccountMembershipsViewModel
{
    public IList<Membership> Memberships { get; set; } = [];

    /// <summary>
    /// Gets or sets the signed-in user, to tell the memberships they bought from the ones they are one of the people of.
    /// </summary>
    public string UserId { get; set; }
}

public class MembershipDetailViewModel
{
    public Membership Membership { get; set; }

    public IReadOnlyList<MembershipVisit> Visits { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of the records the people are, by reference.
    /// </summary>
    public IReadOnlyDictionary<PartyRef, string> PartyNames { get; set; } = new Dictionary<PartyRef, string>();
}

public class MembershipCheckInViewModel
{
    /// <summary>
    /// Gets or sets the card number as scanned or typed.
    /// </summary>
    public string Card { get; set; }

    [BindNever]
    public MembershipCheckInResult Result { get; set; }

    /// <summary>
    /// Gets or sets whether the user may open the membership, to link to it.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }
}

public class MembershipCardViewModel
{
    /// <summary>
    /// Gets or sets the member's id, or <see langword="null"/> for the buyer's card.
    /// </summary>
    public string MemberId { get; set; }

    public string Name { get; set; }

    public string CardNumber { get; set; }

    /// <summary>
    /// Gets or sets the QR code of the card number, as SVG markup made by the server.
    /// </summary>
    public string QrSvg { get; set; }
}

public class AccountMembershipCardViewModel
{
    public Membership Membership { get; set; }

    public IReadOnlyList<MembershipCardViewModel> Cards { get; set; } = [];

    public bool IsBuyer { get; set; }

    public bool CanAddPeople { get; set; }
}
